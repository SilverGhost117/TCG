using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Deck;
using Aethercrown.Core.Import;
using NUnit.Framework;

namespace Aethercrown.Tests
{
    [TestFixture]
    public sealed class DeckValidatorTests
    {
        private CardDatabase _database;

        [SetUp]
        public void SetUp()
        {
            _database = BuildSampleDatabaseViaCsv();
        }

        [Test]
        public void Validate_Legal40CardDeckMixingAllThreeSubFactionsAndNeutralWith3Legendaries_IsValid()
        {
            List<string> deck = BuildValid40CardSolaraDeck();

            DeckValidationResult result = DeckValidator.Validate(Faction.Solara, deck, _database);

            Assert.IsTrue(result.IsValid, FormatErrors(result));
            Assert.AreEqual(0, result.Errors.Count);
        }

        [Test]
        public void Validate_TokenCardInDeck_FailsWithTokenNotAllowedInDeck()
        {
            CardData token = _database.GetCard("SOL_T01");
            Assert.IsTrue(token.IsToken);
            Assert.IsFalse(DeckValidator.IsCardLegalForFaction(token, Faction.Solara));

            List<string> deck = BuildValid40CardSolaraDeck();
            deck[0] = "SOL_T01"; // Replace 1 legal card with a same-faction token while keeping deck size == 40.

            DeckValidationResult result = DeckValidator.Validate(Faction.Solara, deck, _database);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(result.Errors.Any(e =>
                e.Code == DeckValidationErrorCode.TokenNotAllowedInDeck &&
                e.CardId == "SOL_T01"));
        }

        [Test]
        public void Validate_DeckSizeUnderOrOver40_FailsWithInvalidDeckSize()
        {
            List<string> underDeck = BuildValid40CardSolaraDeck();
            underDeck.RemoveAt(underDeck.Count - 1); // 39 cards

            DeckValidationResult underResult = DeckValidator.Validate(Faction.Solara, underDeck, _database);
            Assert.IsFalse(underResult.IsValid);
            Assert.IsTrue(underResult.Errors.Any(e => e.Code == DeckValidationErrorCode.InvalidDeckSize));

            List<string> overDeck = BuildValid40CardSolaraDeck();
            overDeck.Add("NEU_004"); // 41 cards

            DeckValidationResult overResult = DeckValidator.Validate(Faction.Solara, overDeck, _database);
            Assert.IsFalse(overResult.IsValid);
            Assert.IsTrue(overResult.Errors.Any(e => e.Code == DeckValidationErrorCode.InvalidDeckSize));
        }

        [Test]
        public void Validate_MoreThanThreeCopiesOfAnyCard_FailsWithCopyLimitExceeded()
        {
            List<string> deck = BuildValid40CardSolaraDeck();
            // SOL_001 already has 3 copies; replace a different card with a 4th copy of SOL_001.
            int replaceIdx = deck.FindIndex(id => id == "NEU_001");
            deck[replaceIdx] = "SOL_001";

            DeckValidationResult result = DeckValidator.Validate(Faction.Solara, deck, _database);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(result.Errors.Any(e =>
                e.Code == DeckValidationErrorCode.CopyLimitExceeded &&
                e.CardId == "SOL_001"));
        }

        [Test]
        public void Validate_OffFactionCardInDeck_FailsWithIllegalFaction()
        {
            CardData umbralCard = _database.GetCard("UMB_001");
            Assert.IsFalse(DeckValidator.IsCardLegalForFaction(umbralCard, Faction.Solara));
            Assert.IsTrue(DeckValidator.IsCardLegalForFaction(umbralCard, Faction.Umbral));

            List<string> deck = BuildValid40CardSolaraDeck();
            deck[0] = "UMB_001";

            DeckValidationResult result = DeckValidator.Validate(Faction.Solara, deck, _database);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(result.Errors.Any(e =>
                e.Code == DeckValidationErrorCode.IllegalFaction &&
                e.CardId == "UMB_001"));
        }

        [Test]
        public void Validate_NeutralAsMainFaction_FailsWithInvalidMainFaction()
        {
            List<string> deck = BuildValid40CardSolaraDeck();

            DeckValidationResult result = DeckValidator.Validate(Faction.Neutral, deck, _database);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(result.Errors.Any(e => e.Code == DeckValidationErrorCode.InvalidMainFaction));
        }

        [Test]
        public void Validate_UnknownCardIdAndMultipleSimultaneousViolations_ReportsAllErrors()
        {
            var deck = new List<string>
            {
                "SOL_001", "SOL_001", "SOL_001", "SOL_001", // 4 copies -> CopyLimitExceeded
                "SOL_T01",                                  // Token -> TokenNotAllowedInDeck
                "UMB_001",                                  // Off-faction -> IllegalFaction
                "DOES_NOT_EXIST"                            // Unknown -> UnknownCardId
            }; // Size 7 -> InvalidDeckSize

            DeckValidationResult result = DeckValidator.Validate(Faction.Solara, deck, _database);

            Assert.IsFalse(result.IsValid);
            Assert.IsTrue(result.Errors.Any(e => e.Code == DeckValidationErrorCode.InvalidDeckSize));
            Assert.IsTrue(result.Errors.Any(e => e.Code == DeckValidationErrorCode.CopyLimitExceeded && e.CardId == "SOL_001"));
            Assert.IsTrue(result.Errors.Any(e => e.Code == DeckValidationErrorCode.TokenNotAllowedInDeck && e.CardId == "SOL_T01"));
            Assert.IsTrue(result.Errors.Any(e => e.Code == DeckValidationErrorCode.IllegalFaction && e.CardId == "UMB_001"));
            Assert.IsTrue(result.Errors.Any(e => e.Code == DeckValidationErrorCode.UnknownCardId && e.CardId == "DOES_NOT_EXIST"));
        }

        private static List<string> BuildValid40CardSolaraDeck()
        {
            // 13 distinct cards x 3 copies = 39 + 1 copy of NEU_004 = 40 cards total.
            // Mixes all 3 Solara Sub-Factions (DawnbladeVanguard, AegisCitadel, RadiantChoir), Universal, and Neutral,
            // and includes 3 copies of a Legendary card (SOL_010) to verify uniform 3-copy rule.
            string[] threeOfIds =
            {
                "SOL_001", // DawnbladeVanguard (Common)
                "SOL_002", // DawnbladeVanguard (Rare)
                "SOL_003", // DawnbladeVanguard (Common)
                "SOL_004", // AegisCitadel (Common)
                "SOL_005", // AegisCitadel (Rare)
                "SOL_006", // AegisCitadel (Epic)
                "SOL_007", // RadiantChoir (Common)
                "SOL_008", // RadiantChoir (Rare)
                "SOL_009", // Universal Solara Spell (Epic)
                "SOL_010", // RadiantChoir (Legendary - 3 copies legal!)
                "NEU_001", // Neutral (Common)
                "NEU_002", // Neutral (Rare)
                "NEU_003"  // Neutral (Epic)
            };

            var deck = new List<string>(DeckRules.RequiredDeckSize);
            for (int i = 0; i < threeOfIds.Length; i++)
            {
                deck.Add(threeOfIds[i]);
                deck.Add(threeOfIds[i]);
                deck.Add(threeOfIds[i]);
            }

            deck.Add("NEU_004"); // 40th card
            return deck;
        }

        private static CardDatabase BuildSampleDatabaseViaCsv()
        {
            var sb = new StringBuilder();
            sb.AppendLine(
                "CardId,CardName,Faction,SubFaction,CardType,Rarity,IsToken,ManaCost,BaseAttack,BaseHealth," +
                "BaseKeywords,BaseEffectScript,BaseCardText,EvoAttack,EvoHealth,EvoKeywords,EvoEffectScript," +
                "EvoCardText,ArtPromptTag,ArtAssetPath");

            AppendUnit(sb, "SOL_001", "Dawnblade Squire", "Solara", "DawnbladeVanguard", "Common", false, 1, 1, 2);
            AppendUnit(sb, "SOL_002", "Dawnblade Captain", "Solara", "DawnbladeVanguard", "Rare", false, 3, 2, 3);
            AppendUnit(sb, "SOL_003", "Vanguard Lancer", "Solara", "DawnbladeVanguard", "Common", false, 2, 2, 2);
            AppendUnit(sb, "SOL_004", "Citadel Sentinel", "Solara", "AegisCitadel", "Common", false, 2, 1, 4);
            AppendUnit(sb, "SOL_005", "Aegis Shieldbearer", "Solara", "AegisCitadel", "Rare", false, 4, 3, 5);
            AppendUnit(sb, "SOL_006", "Bastion Juggernaut", "Solara", "AegisCitadel", "Epic", false, 6, 5, 7);
            AppendUnit(sb, "SOL_007", "Choir Acolyte", "Solara", "RadiantChoir", "Common", false, 1, 1, 1);
            AppendUnit(sb, "SOL_008", "Solar Cantor", "Solara", "RadiantChoir", "Rare", false, 3, 2, 4);
            sb.AppendLine("SOL_009,Solar Blessing,Solara,Universal,Spell,Epic,FALSE,2,0,0,,OnPlay:HealLeader(3),\"Heal 3.\",0,0,,,,\"golden sunbeam\",Art/Cards/SOL_009");
            AppendUnit(sb, "SOL_010", "Archon of Aethelgard", "Solara", "RadiantChoir", "Legendary", false, 7, 6, 6);
            AppendUnit(sb, "SOL_T01", "Sun Squire", "Solara", "DawnbladeVanguard", "Common", true, 1, 1, 1);

            AppendUnit(sb, "UMB_001", "Bone Reaver", "Umbral", "OssuaryLegion", "Common", false, 2, 2, 2);

            AppendUnit(sb, "NEU_001", "Crossroads Guard", "Neutral", "Universal", "Common", false, 2, 2, 2);
            AppendUnit(sb, "NEU_002", "Relic Hunter", "Neutral", "Universal", "Rare", false, 3, 3, 3);
            AppendUnit(sb, "NEU_003", "Wandering Sage", "Neutral", "Universal", "Epic", false, 4, 3, 4);
            AppendUnit(sb, "NEU_004", "Aether Pilgrim", "Neutral", "Universal", "Legendary", false, 5, 4, 5);

            var importer = new CardCsvImporter();
            CardCsvImportResult result = importer.ImportFromString(sb.ToString());
            Assert.IsTrue(result.IsSuccess, string.Join(Environment.NewLine, result.Errors.Select(e => e.ToString())));
            return result.BuildDatabase();
        }

        private static void AppendUnit(
            StringBuilder sb,
            string cardId,
            string name,
            string faction,
            string subFaction,
            string rarity,
            bool isToken,
            int mana,
            int atk,
            int hp)
        {
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},Unit,{4},{5},{6},{7},{8},,,\"\",{9},{10},,,,\"unit art\",Art/Cards/{0}\n",
                cardId,
                name,
                faction,
                subFaction,
                rarity,
                isToken ? "TRUE" : "FALSE",
                mana,
                atk,
                hp,
                atk + 2,
                hp + 2);
        }

        private static string FormatErrors(DeckValidationResult result)
        {
            return string.Join(Environment.NewLine, result.Errors.Select(e => e.ToString()));
        }
    }
}
