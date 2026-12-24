using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Aethercrown.Core.Cards;

namespace Aethercrown.Core.Import
{
    /// <summary>
    /// Pure C# runtime and Editor-shared importer that parses and strictly validates
    /// Docs/CARD_DATABASE.csv against the 20-column schema in GDD Section 7.3.
    /// </summary>
    public sealed class CardCsvImporter
    {
        private static readonly Regex CollectibleCardIdRegex = new Regex(
            @"^(SOL|UMB|SYL|PYR|AST|NEU)_\d{3}$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex TokenCardIdRegex = new Regex(
            @"^(SOL|UMB|SYL|PYR|AST|NEU)_T\d{2,3}$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>
        /// Reads and imports a UTF-8 CSV file from disk.
        /// </summary>
        public CardCsvImportResult ImportFromFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return new CardCsvImportResult(
                    Array.Empty<CardData>(),
                    new[]
                    {
                        new CardCsvValidationError(
                            0,
                            string.Empty,
                            "File",
                            CardCsvValidationErrorCode.FileNotFound,
                            "CSV file path cannot be null or empty.")
                    });
            }

            if (!File.Exists(filePath))
            {
                return new CardCsvImportResult(
                    Array.Empty<CardData>(),
                    new[]
                    {
                        new CardCsvValidationError(
                            0,
                            string.Empty,
                            "File",
                            CardCsvValidationErrorCode.FileNotFound,
                            string.Format(CultureInfo.InvariantCulture, "CSV file not found at '{0}'.", filePath))
                    });
            }

            string content = File.ReadAllText(filePath, new UTF8Encoding(false));
            return ImportFromString(content);
        }

        /// <summary>
        /// Reads and imports CSV content from a <see cref="TextReader"/>.
        /// </summary>
        public CardCsvImportResult ImportFromReader(TextReader reader)
        {
            if (reader == null)
            {
                throw new ArgumentNullException(nameof(reader));
            }

            return ImportFromString(reader.ReadToEnd());
        }

        /// <summary>
        /// Parses and validates raw RFC 4180 CSV text against the 20-column schema in GDD Section 7.3.
        /// </summary>
        public CardCsvImportResult ImportFromString(string csvContent)
        {
            var errors = new List<CardCsvValidationError>();
            var cards = new List<CardData>();

            if (string.IsNullOrWhiteSpace(csvContent))
            {
                errors.Add(new CardCsvValidationError(
                    0,
                    string.Empty,
                    "File",
                    CardCsvValidationErrorCode.EmptyInput,
                    "CSV content is empty."));
                return new CardCsvImportResult(cards, errors);
            }

            CsvParseResult parseResult = Rfc4180CsvParser.Parse(csvContent);
            for (int i = 0; i < parseResult.Errors.Count; i++)
            {
                CsvSyntaxError syntaxError = parseResult.Errors[i];
                errors.Add(new CardCsvValidationError(
                    syntaxError.LineNumber,
                    string.Empty,
                    "Row",
                    CardCsvValidationErrorCode.CsvSyntaxError,
                    syntaxError.Message));
            }

            if (parseResult.Records.Count == 0)
            {
                if (errors.Count == 0)
                {
                    errors.Add(new CardCsvValidationError(
                        0,
                        string.Empty,
                        "File",
                        CardCsvValidationErrorCode.EmptyInput,
                        "CSV contains no records."));
                }

                return new CardCsvImportResult(cards, errors);
            }

            CsvRecord headerRecord = parseResult.Records[0];
            if (!ValidateHeader(headerRecord, errors))
            {
                return new CardCsvImportResult(cards, errors);
            }

            var seenCardIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int rowIndex = 1; rowIndex < parseResult.Records.Count; rowIndex++)
            {
                CsvRecord record = parseResult.Records[rowIndex];
                if (TryParseCardRow(record, seenCardIds, errors, out CardData card))
                {
                    cards.Add(card);
                }
            }

            return new CardCsvImportResult(cards, errors);
        }

        private static bool ValidateHeader(CsvRecord headerRecord, List<CardCsvValidationError> errors)
        {
            bool valid = true;

            if (headerRecord.Fields.Count != CardCsvSchema.ExpectedColumnCount)
            {
                errors.Add(new CardCsvValidationError(
                    headerRecord.LineNumber,
                    string.Empty,
                    "Header",
                    CardCsvValidationErrorCode.InvalidHeader,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Header must contain exactly {0} columns, but found {1}.",
                        CardCsvSchema.ExpectedColumnCount,
                        headerRecord.Fields.Count)));
                return false;
            }

            for (int col = 0; col < CardCsvSchema.ExpectedColumnCount; col++)
            {
                string expected = CardCsvSchema.ExpectedHeaders[col];
                string actual = headerRecord.Fields[col];
                if (!string.Equals(expected, actual, StringComparison.Ordinal))
                {
                    errors.Add(new CardCsvValidationError(
                        headerRecord.LineNumber,
                        string.Empty,
                        "Header",
                        CardCsvValidationErrorCode.InvalidHeader,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Column {0} header must be '{1}', but found '{2}'.",
                            col + 1,
                            expected,
                            actual)));
                    valid = false;
                }
            }

            return valid;
        }

        private static bool TryParseCardRow(
            CsvRecord record,
            HashSet<string> seenCardIds,
            List<CardCsvValidationError> errors,
            out CardData card)
        {
            card = null;
            int line = record.LineNumber;

            if (record.Fields.Count != CardCsvSchema.ExpectedColumnCount)
            {
                string rawId = record.Fields.Count > 0 ? record.Fields[0].Trim() : string.Empty;
                errors.Add(new CardCsvValidationError(
                    line,
                    rawId,
                    "Row",
                    CardCsvValidationErrorCode.InvalidColumnCount,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Expected {0} columns, but found {1}.",
                        CardCsvSchema.ExpectedColumnCount,
                        record.Fields.Count)));
                return false;
            }

            int errorCountBefore = errors.Count;

            string cardId = record.Fields[CardCsvSchema.ColCardId].Trim();
            string cardName = record.Fields[CardCsvSchema.ColCardName].Trim();
            string rawFaction = record.Fields[CardCsvSchema.ColFaction].Trim();
            string rawSubFaction = record.Fields[CardCsvSchema.ColSubFaction].Trim();
            string rawCardType = record.Fields[CardCsvSchema.ColCardType].Trim();
            string rawRarity = record.Fields[CardCsvSchema.ColRarity].Trim();
            string rawIsToken = record.Fields[CardCsvSchema.ColIsToken].Trim();
            string rawManaCost = record.Fields[CardCsvSchema.ColManaCost].Trim();
            string rawBaseAttack = record.Fields[CardCsvSchema.ColBaseAttack].Trim();
            string rawBaseHealth = record.Fields[CardCsvSchema.ColBaseHealth].Trim();
            string rawBaseKeywords = record.Fields[CardCsvSchema.ColBaseKeywords];
            string rawBaseEffectScript = record.Fields[CardCsvSchema.ColBaseEffectScript];
            string baseCardText = record.Fields[CardCsvSchema.ColBaseCardText];
            string rawEvoAttack = record.Fields[CardCsvSchema.ColEvoAttack].Trim();
            string rawEvoHealth = record.Fields[CardCsvSchema.ColEvoHealth].Trim();
            string rawEvoKeywords = record.Fields[CardCsvSchema.ColEvoKeywords];
            string rawEvoEffectScript = record.Fields[CardCsvSchema.ColEvoEffectScript];
            string evoCardText = record.Fields[CardCsvSchema.ColEvoCardText];
            string artPromptTag = record.Fields[CardCsvSchema.ColArtPromptTag].Trim();
            string artAssetPath = record.Fields[CardCsvSchema.ColArtAssetPath].Trim();

            // 1. CardId (presence & uniqueness; format/prefix validated once Faction & IsToken are parsed)
            bool hasCardId = !string.IsNullOrEmpty(cardId);
            if (!hasCardId)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    string.Empty,
                    "CardId",
                    CardCsvValidationErrorCode.MissingCardId,
                    "CardId is required and cannot be empty."));
            }
            else if (!seenCardIds.Add(cardId))
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "CardId",
                    CardCsvValidationErrorCode.DuplicateCardId,
                    string.Format(CultureInfo.InvariantCulture, "Duplicate CardId '{0}'.", cardId)));
            }

            // 2. CardName
            if (string.IsNullOrEmpty(cardName))
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "CardName",
                    CardCsvValidationErrorCode.MissingCardName,
                    "CardName is required and cannot be empty."));
            }
            else if (cardName.Length > CardCsvSchema.MaxCardNameLength)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "CardName",
                    CardCsvValidationErrorCode.CardNameTooLong,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "CardName '{0}' has length {1}, exceeding maximum of {2} characters.",
                        cardName,
                        cardName.Length,
                        CardCsvSchema.MaxCardNameLength)));
            }

            // 3. Faction
            bool hasFaction = TryParseStrictEnum(rawFaction, out Faction faction);
            if (!hasFaction)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "Faction",
                    CardCsvValidationErrorCode.InvalidEnum,
                    string.Format(CultureInfo.InvariantCulture, "Invalid Faction '{0}'.", rawFaction)));
            }

            // 4. SubFaction
            bool hasSubFaction = TryParseStrictEnum(rawSubFaction, out SubFaction subFaction);
            if (!hasSubFaction)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "SubFaction",
                    CardCsvValidationErrorCode.InvalidEnum,
                    string.Format(CultureInfo.InvariantCulture, "Invalid SubFaction '{0}'.", rawSubFaction)));
            }
            else if (hasFaction && !FactionRules.IsSubFactionCompatible(faction, subFaction))
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "SubFaction",
                    CardCsvValidationErrorCode.SubFactionMismatch,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "SubFaction '{0}' is not valid for Faction '{1}'.",
                        subFaction,
                        faction)));
            }

            // 5. CardType
            bool hasCardType = TryParseStrictEnum(rawCardType, out CardType cardType);
            if (!hasCardType)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "CardType",
                    CardCsvValidationErrorCode.InvalidEnum,
                    string.Format(CultureInfo.InvariantCulture, "Invalid CardType '{0}'.", rawCardType)));
            }

            // 6. Rarity
            bool hasRarity = TryParseStrictEnum(rawRarity, out Rarity rarity);
            if (!hasRarity)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "Rarity",
                    CardCsvValidationErrorCode.InvalidEnum,
                    string.Format(CultureInfo.InvariantCulture, "Invalid Rarity '{0}'.", rawRarity)));
            }

            // 7. IsToken (strict TRUE / FALSE)
            bool hasIsToken = TryParseStrictBool(rawIsToken, out bool isToken);
            if (!hasIsToken)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "IsToken",
                    CardCsvValidationErrorCode.InvalidBoolean,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "IsToken must be strictly 'TRUE' or 'FALSE', got '{0}'.",
                        rawIsToken)));
            }

            // Cross-validate CardId format against Faction and IsToken.
            if (hasCardId)
            {
                ValidateCardIdFormat(line, cardId, hasFaction, faction, hasIsToken, isToken, errors);
            }

            // 8. ManaCost (0..10)
            bool hasManaCost = TryParseInt(rawManaCost, out int manaCost);
            if (!hasManaCost)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "ManaCost",
                    CardCsvValidationErrorCode.InvalidInteger,
                    string.Format(CultureInfo.InvariantCulture, "ManaCost '{0}' is not a valid integer.", rawManaCost)));
            }
            else if (manaCost < CardCsvSchema.MinManaCost || manaCost > CardCsvSchema.MaxManaCost)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "ManaCost",
                    CardCsvValidationErrorCode.ManaCostOutOfRange,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "ManaCost must be between {0} and {1}, got {2}.",
                        CardCsvSchema.MinManaCost,
                        CardCsvSchema.MaxManaCost,
                        manaCost)));
            }

            // 9. BaseAttack
            bool hasBaseAttack = TryParseInt(rawBaseAttack, out int baseAttack);
            if (!hasBaseAttack)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "BaseAttack",
                    CardCsvValidationErrorCode.InvalidInteger,
                    string.Format(CultureInfo.InvariantCulture, "BaseAttack '{0}' is not a valid integer.", rawBaseAttack)));
            }

            // 10. BaseHealth
            bool hasBaseHealth = TryParseInt(rawBaseHealth, out int baseHealth);
            if (!hasBaseHealth)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "BaseHealth",
                    CardCsvValidationErrorCode.InvalidInteger,
                    string.Format(CultureInfo.InvariantCulture, "BaseHealth '{0}' is not a valid integer.", rawBaseHealth)));
            }

            // 11. BaseKeywords (pipe-delimited)
            List<KeywordEntry> baseKeywords = ParseKeywordList(
                rawBaseKeywords,
                line,
                cardId,
                "BaseKeywords",
                hasCardType,
                cardType,
                errors);

            // 12. BaseEffectScript (pipe-delimited)
            List<string> baseEffectScripts = ParsePipeStringList(
                rawBaseEffectScript,
                line,
                cardId,
                "BaseEffectScript",
                errors);

            // 14. EvoAttack
            bool hasEvoAttack = TryParseInt(rawEvoAttack, out int evoAttack);
            if (!hasEvoAttack)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "EvoAttack",
                    CardCsvValidationErrorCode.InvalidInteger,
                    string.Format(CultureInfo.InvariantCulture, "EvoAttack '{0}' is not a valid integer.", rawEvoAttack)));
            }

            // 15. EvoHealth
            bool hasEvoHealth = TryParseInt(rawEvoHealth, out int evoHealth);
            if (!hasEvoHealth)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "EvoHealth",
                    CardCsvValidationErrorCode.InvalidInteger,
                    string.Format(CultureInfo.InvariantCulture, "EvoHealth '{0}' is not a valid integer.", rawEvoHealth)));
            }

            // 16. EvoKeywords (pipe-delimited)
            List<KeywordEntry> evoKeywords = ParseKeywordList(
                rawEvoKeywords,
                line,
                cardId,
                "EvoKeywords",
                hasCardType,
                cardType,
                errors);

            // 17. EvoEffectScript (pipe-delimited)
            List<string> evoEffectScripts = ParsePipeStringList(
                rawEvoEffectScript,
                line,
                cardId,
                "EvoEffectScript",
                errors);

            // CardType-specific stat and Evolution constraints
            if (hasCardType)
            {
                ValidateCardTypeConstraints(
                    line,
                    cardId,
                    cardType,
                    hasBaseAttack,
                    baseAttack,
                    hasBaseHealth,
                    baseHealth,
                    hasEvoAttack,
                    evoAttack,
                    hasEvoHealth,
                    evoHealth,
                    evoKeywords,
                    evoEffectScripts,
                    evoCardText,
                    errors);
            }

            // 20. ArtAssetPath
            if (string.IsNullOrEmpty(artAssetPath))
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "ArtAssetPath",
                    CardCsvValidationErrorCode.MissingArtAssetPath,
                    "ArtAssetPath is required and cannot be empty."));
            }

            if (errors.Count > errorCountBefore)
            {
                return false;
            }

            var baseState = new CardStateData(
                baseAttack,
                baseHealth,
                baseKeywords,
                baseEffectScripts,
                baseCardText);

            CardStateData evolvedState = cardType == CardType.Unit
                ? new CardStateData(evoAttack, evoHealth, evoKeywords, evoEffectScripts, evoCardText)
                : CardStateData.Empty;

            card = new CardData(
                cardId,
                cardName,
                faction,
                subFaction,
                cardType,
                rarity,
                isToken,
                manaCost,
                baseState,
                evolvedState,
                artPromptTag,
                artAssetPath);

            return true;
        }

        private static void ValidateCardIdFormat(
            int line,
            string cardId,
            bool hasFaction,
            Faction faction,
            bool hasIsToken,
            bool isToken,
            List<CardCsvValidationError> errors)
        {
            if (hasIsToken)
            {
                Regex expectedRegex = isToken ? TokenCardIdRegex : CollectibleCardIdRegex;
                if (!expectedRegex.IsMatch(cardId))
                {
                    string expectedPattern = isToken
                        ? "<3-letter Faction>_T<2-or-3-digit Num> (e.g. SOL_T01)"
                        : "<3-letter Faction>_<3-digit Num> (e.g. SOL_001)";
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        "CardId",
                        CardCsvValidationErrorCode.InvalidCardIdFormat,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "CardId '{0}' does not match required format {1} for IsToken={2}.",
                            cardId,
                            expectedPattern,
                            isToken ? "TRUE" : "FALSE")));
                    return;
                }
            }
            else if (!CollectibleCardIdRegex.IsMatch(cardId) && !TokenCardIdRegex.IsMatch(cardId))
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "CardId",
                    CardCsvValidationErrorCode.InvalidCardIdFormat,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "CardId '{0}' does not match required <FAC>_<NNN> or <FAC>_T<NN> format.",
                        cardId)));
                return;
            }

            if (hasFaction)
            {
                string expectedPrefix = FactionRules.GetCardIdPrefix(faction);
                if (!cardId.StartsWith(expectedPrefix + "_", StringComparison.Ordinal))
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        "CardId",
                        CardCsvValidationErrorCode.InvalidCardIdFormat,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "CardId '{0}' must start with prefix '{1}_' for Faction '{2}'.",
                            cardId,
                            expectedPrefix,
                            faction)));
                }
            }
        }

        private static void ValidateCardTypeConstraints(
            int line,
            string cardId,
            CardType cardType,
            bool hasBaseAttack,
            int baseAttack,
            bool hasBaseHealth,
            int baseHealth,
            bool hasEvoAttack,
            int evoAttack,
            bool hasEvoHealth,
            int evoHealth,
            List<KeywordEntry> evoKeywords,
            List<string> evoEffectScripts,
            string evoCardText,
            List<CardCsvValidationError> errors)
        {
            if (cardType == CardType.Unit)
            {
                if (hasBaseAttack && baseAttack < 0)
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        "BaseAttack",
                        CardCsvValidationErrorCode.InvalidStatValue,
                        string.Format(CultureInfo.InvariantCulture, "Unit BaseAttack must be >= 0, got {0}.", baseAttack)));
                }

                if (hasBaseHealth && baseHealth < 1)
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        "BaseHealth",
                        CardCsvValidationErrorCode.InvalidStatValue,
                        string.Format(CultureInfo.InvariantCulture, "Unit BaseHealth must be >= 1, got {0}.", baseHealth)));
                }

                if (hasEvoAttack && evoAttack < 0)
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        "EvoAttack",
                        CardCsvValidationErrorCode.InvalidStatValue,
                        string.Format(CultureInfo.InvariantCulture, "Unit EvoAttack must be >= 0, got {0}.", evoAttack)));
                }

                if (hasEvoHealth && evoHealth < 1)
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        "EvoHealth",
                        CardCsvValidationErrorCode.InvalidStatValue,
                        string.Format(CultureInfo.InvariantCulture, "Unit EvoHealth must be >= 1, got {0}.", evoHealth)));
                }

                return;
            }

            // Spell or Relic
            if (hasBaseAttack && baseAttack != 0)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "BaseAttack",
                    CardCsvValidationErrorCode.InvalidStatValue,
                    string.Format(CultureInfo.InvariantCulture, "{0} BaseAttack must be 0, got {1}.", cardType, baseAttack)));
            }

            if (cardType == CardType.Spell)
            {
                if (hasBaseHealth && baseHealth != 0)
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        "BaseHealth",
                        CardCsvValidationErrorCode.InvalidStatValue,
                        string.Format(CultureInfo.InvariantCulture, "Spell BaseHealth must be 0, got {0}.", baseHealth)));
                }
            }
            else if (cardType == CardType.Relic)
            {
                if (hasBaseHealth && baseHealth < 0)
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        "BaseHealth",
                        CardCsvValidationErrorCode.InvalidStatValue,
                        string.Format(CultureInfo.InvariantCulture, "Relic Countdown (BaseHealth) must be >= 0, got {0}.", baseHealth)));
                }
            }

            if (hasEvoAttack && evoAttack != 0)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "EvoAttack",
                    CardCsvValidationErrorCode.NonUnitHasEvolvedData,
                    string.Format(CultureInfo.InvariantCulture, "{0} EvoAttack must be 0, got {1}.", cardType, evoAttack)));
            }

            if (hasEvoHealth && evoHealth != 0)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "EvoHealth",
                    CardCsvValidationErrorCode.NonUnitHasEvolvedData,
                    string.Format(CultureInfo.InvariantCulture, "{0} EvoHealth must be 0, got {1}.", cardType, evoHealth)));
            }

            if (evoKeywords.Count > 0)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "EvoKeywords",
                    CardCsvValidationErrorCode.NonUnitHasEvolvedData,
                    string.Format(CultureInfo.InvariantCulture, "{0} cards cannot define EvoKeywords.", cardType)));
            }

            if (evoEffectScripts.Count > 0)
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "EvoEffectScript",
                    CardCsvValidationErrorCode.NonUnitHasEvolvedData,
                    string.Format(CultureInfo.InvariantCulture, "{0} cards cannot define EvoEffectScript.", cardType)));
            }

            if (!string.IsNullOrWhiteSpace(evoCardText))
            {
                errors.Add(new CardCsvValidationError(
                    line,
                    cardId,
                    "EvoCardText",
                    CardCsvValidationErrorCode.NonUnitHasEvolvedData,
                    string.Format(CultureInfo.InvariantCulture, "{0} cards cannot define EvoCardText.", cardType)));
            }
        }

        private static List<KeywordEntry> ParseKeywordList(
            string raw,
            int line,
            string cardId,
            string columnName,
            bool hasCardType,
            CardType cardType,
            List<CardCsvValidationError> errors)
        {
            var result = new List<KeywordEntry>();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return result;
            }

            string[] tokens = raw.Split(CardCsvSchema.MultiValueDelimiter);
            var seenKeywords = new HashSet<CardKeyword>();

            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i].Trim();
                if (string.IsNullOrEmpty(token))
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        columnName,
                        CardCsvValidationErrorCode.InvalidKeyword,
                        "Pipe-delimited keyword list contains an empty entry."));
                    continue;
                }

                if (!KeywordEntry.TryParse(token, out KeywordEntry entry, out string errorMsg))
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        columnName,
                        CardCsvValidationErrorCode.InvalidKeyword,
                        errorMsg));
                    continue;
                }

                if (hasCardType && entry.Keyword == CardKeyword.Countdown && cardType != CardType.Relic)
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        columnName,
                        CardCsvValidationErrorCode.InvalidKeyword,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Keyword 'Countdown' is only valid on Relic cards, not '{0}'.",
                            cardType)));
                    continue;
                }

                if (!seenKeywords.Add(entry.Keyword))
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        columnName,
                        CardCsvValidationErrorCode.DuplicateKeyword,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Duplicate keyword '{0}' in {1}.",
                            entry.Keyword,
                            columnName)));
                    continue;
                }

                result.Add(entry);
            }

            return result;
        }

        private static List<string> ParsePipeStringList(
            string raw,
            int line,
            string cardId,
            string columnName,
            List<CardCsvValidationError> errors)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return result;
            }

            string[] segments = raw.Split(CardCsvSchema.MultiValueDelimiter);
            for (int i = 0; i < segments.Length; i++)
            {
                string segment = segments[i].Trim();
                if (string.IsNullOrEmpty(segment))
                {
                    errors.Add(new CardCsvValidationError(
                        line,
                        cardId,
                        columnName,
                        CardCsvValidationErrorCode.InvalidEffectScript,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Pipe-delimited {0} contains an empty clause.",
                            columnName)));
                    continue;
                }

                result.Add(segment);
            }

            return result;
        }

        private static bool TryParseStrictEnum<TEnum>(string raw, out TEnum value)
            where TEnum : struct, Enum
        {
            value = default;
            if (string.IsNullOrEmpty(raw))
            {
                return false;
            }

            // Guard against C#'s Enum.TryParse accepting raw integers like "0" or "99".
            char first = raw[0];
            if (char.IsDigit(first) || first == '-' || first == '+')
            {
                return false;
            }

            return Enum.TryParse(raw, false, out value) && Enum.IsDefined(typeof(TEnum), value);
        }

        private static bool TryParseStrictBool(string raw, out bool value)
        {
            if (string.Equals(raw, "TRUE", StringComparison.Ordinal))
            {
                value = true;
                return true;
            }

            if (string.Equals(raw, "FALSE", StringComparison.Ordinal))
            {
                value = false;
                return true;
            }

            value = false;
            return false;
        }

        private static bool TryParseInt(string raw, out int value)
        {
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }
    }
}
