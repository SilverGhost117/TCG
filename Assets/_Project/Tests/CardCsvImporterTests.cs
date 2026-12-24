using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Import;
using NUnit.Framework;

namespace Aethercrown.Tests
{
    [TestFixture]
    public sealed class CardCsvImporterTests
    {
        private const string ValidHeader =
            "CardId,CardName,Faction,SubFaction,CardType,Rarity,IsToken,ManaCost,BaseAttack,BaseHealth," +
            "BaseKeywords,BaseEffectScript,BaseCardText,EvoAttack,EvoHealth,EvoKeywords,EvoEffectScript," +
            "EvoCardText,ArtPromptTag,ArtAssetPath";

        private CardCsvImporter _importer;

        [SetUp]
        public void SetUp()
        {
            _importer = new CardCsvImporter();
        }

        [Test]
        public void ImportFromString_GddSampleRows_ParsesBaseAndEvolvedStatesAccurately()
        {
            string csv = string.Join(
                "\n",
                ValidHeader,
                "SOL_001,Dawnblade Captain,Solara,DawnbladeVanguard,Unit,Rare,FALSE,3,2,3,Ward,\"OnPlay:Summon(SOL_T01,1)\",\"Ward. On Play: Summon a 1/1 Squire.\",4,5,Ward,\"OnEvolve:BuffAllAllies(1,1)\",\"Ward. On Evolve: Give all other allied units +1/+1.\",\"armored sun paladin raising golden broadsword on a sunlit citadel bridge\",Art/Cards/SOL_001",
                "SOL_T01,Sun Squire,Solara,DawnbladeVanguard,Unit,Common,TRUE,1,1,1,,,\"\",3,3,,,,\"young squire holding an ivory kite shield and spear\",Art/Cards/SOL_T01");

            CardCsvImportResult result = _importer.ImportFromString(csv);

            Assert.IsTrue(result.IsSuccess, FormatErrors(result));
            Assert.AreEqual(2, result.Cards.Count);

            CardDatabase db = result.BuildDatabase();
            Assert.AreEqual(2, db.Count);
            Assert.AreEqual(1, db.GetCollectibleCards().Count);
            Assert.AreEqual(1, db.GetTokens().Count);

            CardData captain = db.GetCard("SOL_001");
            Assert.AreEqual("Dawnblade Captain", captain.CardName);
            Assert.AreEqual(Faction.Solara, captain.Faction);
            Assert.AreEqual(SubFaction.DawnbladeVanguard, captain.SubFaction);
            Assert.AreEqual(CardType.Unit, captain.CardType);
            Assert.AreEqual(Rarity.Rare, captain.Rarity);
            Assert.IsFalse(captain.IsToken);
            Assert.IsTrue(captain.IsCollectible);
            Assert.AreEqual(3, captain.ManaCost);
            Assert.IsTrue(captain.CanEvolve);

            // Base state
            Assert.AreEqual(2, captain.BaseState.Attack);
            Assert.AreEqual(3, captain.BaseState.Health);
            Assert.AreEqual(1, captain.BaseKeywords.Count);
            Assert.IsTrue(captain.BaseState.HasKeyword(CardKeyword.Ward));
            Assert.AreEqual(1, captain.BaseEffectScripts.Count);
            Assert.AreEqual("OnPlay:Summon(SOL_T01,1)", captain.BaseEffectScripts[0]);
            Assert.AreEqual("Ward. On Play: Summon a 1/1 Squire.", captain.BaseCardText);

            // Evolved state & deltas
            Assert.AreEqual(4, captain.EvolvedState.Attack);
            Assert.AreEqual(5, captain.EvolvedState.Health);
            Assert.AreEqual(2, captain.EvoAttackDelta);
            Assert.AreEqual(2, captain.EvoHealthDelta);
            Assert.AreEqual(1, captain.EvoKeywords.Count);
            Assert.IsTrue(captain.EvolvedState.HasKeyword(CardKeyword.Ward));
            Assert.IsTrue(captain.HasEffectiveEvolvedKeyword(CardKeyword.Ward));
            Assert.IsTrue(captain.HasEffectiveEvolvedKeyword(CardKeyword.Rush));
            Assert.AreEqual(2, captain.EffectiveEvolvedKeywords.Count);
            Assert.AreEqual("OnEvolve:BuffAllAllies(1,1)", captain.EvoEffectScripts[0]);
            Assert.AreEqual("Ward. On Evolve: Give all other allied units +1/+1.", captain.EvoCardText);

            // Art paths
            Assert.AreEqual("Art/Cards/SOL_001", captain.ArtAssetPath);
            Assert.AreEqual("Art/Cards/SOL_001_evo", captain.EvolvedArtAssetPath);

            // Token row
            CardData squire = db.GetCard("SOL_T01");
            Assert.IsTrue(squire.IsToken);
            Assert.IsFalse(squire.IsCollectible);
            Assert.AreEqual(1, squire.BaseAttack);
            Assert.AreEqual(1, squire.BaseHealth);
            Assert.AreEqual(3, squire.EvoAttack);
            Assert.AreEqual(3, squire.EvoHealth);
            Assert.AreEqual(0, squire.BaseKeywords.Count);
            Assert.AreEqual(0, squire.BaseEffectScripts.Count);
            Assert.AreEqual(string.Empty, squire.BaseCardText);
            Assert.IsTrue(squire.HasEffectiveEvolvedKeyword(CardKeyword.Rush));
        }

        [Test]
        public void ImportFromString_Rfc4180Quoting_HandlesCommasEscapedQuotesEmbeddedNewlinesAndCrlf()
        {
            string csv = "\uFEFF" + ValidHeader + "\r\n" +
                "UMB_001,Crimson Arbiter,Umbral,CrimsonCourt,Unit,Epic,FALSE,4,3,4," +
                "Drain|Soulcraft 4,OnPlay:DamageSelf(2)|OnDeath:Draw(1)," +
                "\"Drain. \"\"Blood answers blood,\"\" she whispered.\nSoulcraft 4: Deal 2 damage, then draw 1.\"," +
                "5,6,Drain|Bane,OnEvolve:DamageEnemyUnit(3)|OnEvolve:HealLeader(2)," +
                "\"Drain, Bane.\r\nOn Evolve: Deal 3, heal 2.\"," +
                "\"vampire noble, crimson cloak, obsidian spire\",Art/Cards/UMB_001\r\n" +
                "AST_001,Starlight Bolt,Astral,StarweaverOrder,Spell,Common,FALSE,0,0,0," +
                "Attune,OnPlay:DamageEnemyUnit(2),\"Attune. Deal 2 damage.\",0,0,,,\"\"," +
                "\"sapphire comet bolt\",Art/Cards/AST_001\r\n";

            CardCsvImportResult result = _importer.ImportFromString(csv);

            Assert.IsTrue(result.IsSuccess, FormatErrors(result));
            Assert.AreEqual(2, result.Cards.Count);

            CardData arbiter = result.Cards[0];
            Assert.AreEqual(2, arbiter.BaseKeywords.Count);
            Assert.IsTrue(arbiter.BaseState.HasKeyword(CardKeyword.Drain));
            Assert.IsTrue(arbiter.BaseState.TryGetKeywordParameter(CardKeyword.Soulcraft, out int soulcraftCost));
            Assert.AreEqual(4, soulcraftCost);
            Assert.AreEqual(2, arbiter.BaseEffectScripts.Count);
            Assert.AreEqual("OnPlay:DamageSelf(2)", arbiter.BaseEffectScripts[0]);
            Assert.AreEqual("OnDeath:Draw(1)", arbiter.BaseEffectScripts[1]);
            Assert.AreEqual(
                "Drain. \"Blood answers blood,\" she whispered.\nSoulcraft 4: Deal 2 damage, then draw 1.",
                arbiter.BaseCardText);
            Assert.AreEqual(2, arbiter.EvoKeywords.Count);
            Assert.AreEqual(2, arbiter.EvoEffectScripts.Count);
            Assert.AreEqual("Drain, Bane.\r\nOn Evolve: Deal 3, heal 2.", arbiter.EvoCardText);

            CardData bolt = result.Cards[1];
            Assert.AreEqual(CardType.Spell, bolt.CardType);
            Assert.AreEqual(0, bolt.ManaCost);
            Assert.IsFalse(bolt.CanEvolve);
            Assert.AreEqual(0, bolt.EffectiveEvolvedKeywords.Count);
            Assert.IsTrue(bolt.BaseState.HasKeyword(CardKeyword.Attune));
        }

        [Test]
        public void ImportFromString_ValidCountdownAndPermanentRelics_Succeeds()
        {
            string csv = string.Join(
                "\n",
                ValidHeader,
                "AST_002,Clockwork Orrery,Astral,ClockworkFoundry,Relic,Rare,FALSE,2,0,3,Countdown 3,OnTurnStart:Draw(1),\"Countdown 3. At start of turn, draw 1.\",0,0,,,,\"spinning brass astrolabe\",Art/Cards/AST_002",
                "NEU_001,World-Spire Shard,Neutral,Universal,Relic,Legendary,FALSE,10,0,0,,OnTurnEnd:HealLeader(1),\"Permanent Relic. Heal 1 at end of turn.\",0,0,,,,\"floating crystal obelisk\",Art/Cards/NEU_001");

            CardCsvImportResult result = _importer.ImportFromString(csv);

            Assert.IsTrue(result.IsSuccess, FormatErrors(result));
            Assert.AreEqual(2, result.Cards.Count);
            Assert.AreEqual(3, result.Cards[0].BaseHealth);
            Assert.IsTrue(result.Cards[0].BaseState.TryGetKeywordParameter(CardKeyword.Countdown, out int countdown));
            Assert.AreEqual(3, countdown);
            Assert.AreEqual(10, result.Cards[1].ManaCost);
            Assert.AreEqual(0, result.Cards[1].BaseHealth);
        }

        [Test]
        public void ImportFromString_MissingCardId_ReportsMissingCardIdError()
        {
            string csv = string.Join(
                "\n",
                ValidHeader,
                ",Nameless Soldier,Solara,DawnbladeVanguard,Unit,Common,FALSE,2,2,2,,,\"Vanilla\",4,4,,,,\"soldier\",Art/Cards/SOL_002");

            CardCsvImportResult result = _importer.ImportFromString(csv);

            Assert.IsFalse(result.IsSuccess);
            Assert.IsTrue(result.Errors.Any(e =>
                e.Code == CardCsvValidationErrorCode.MissingCardId &&
                e.ColumnName == "CardId" &&
                e.LineNumber == 2));
            Assert.Throws<InvalidOperationException>(() => result.BuildDatabase());
        }

        [Test]
        public void ImportFromString_DuplicateCardId_ReportsDuplicateCardIdError()
        {
            string csv = string.Join(
                "\n",
                ValidHeader,
                "SOL_001,Dawnblade Captain,Solara,DawnbladeVanguard,Unit,Rare,FALSE,3,2,3,Ward,,\"Ward.\",4,5,Ward,,\"Ward.\",\"paladin\",Art/Cards/SOL_001",
                "SOL_001,Duplicate Captain,Solara,DawnbladeVanguard,Unit,Rare,FALSE,3,2,3,Ward,,\"Ward.\",4,5,Ward,,\"Ward.\",\"paladin\",Art/Cards/SOL_001");

            CardCsvImportResult result = _importer.ImportFromString(csv);

            Assert.IsFalse(result.IsSuccess);
            Assert.IsTrue(result.Errors.Any(e =>
                e.Code == CardCsvValidationErrorCode.DuplicateCardId &&
                e.CardId == "SOL_001" &&
                e.LineNumber == 3));
        }

        [Test]
        public void ImportFromString_InvalidEnumsAndSubFactionMismatch_ReportsErrors()
        {
            string csv = string.Join(
                "\n",
                ValidHeader,
                "SOL_001,Bad Faction,Dragonlands,DawnbladeVanguard,Unit,Common,FALSE,2,2,2,,,\"\",4,4,,,,\"tag\",Art/Cards/SOL_001",
                "SOL_002,Numeric Enum,0,1,0,0,FALSE,2,2,2,,,\"\",4,4,,,,\"tag\",Art/Cards/SOL_002",
                "SOL_003,Wrong SubFaction,Solara,OssuaryLegion,Unit,Common,FALSE,2,2,2,,,\"\",4,4,,,,\"tag\",Art/Cards/SOL_003",
                "SOL_004,Bad Type And Rarity,Solara,Universal,Artifact,Mythic,FALSE,2,2,2,,,\"\",4,4,,,,\"tag\",Art/Cards/SOL_004");

            CardCsvImportResult result = _importer.ImportFromString(csv);

            Assert.IsFalse(result.IsSuccess);
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 2 && e.ColumnName == "Faction" && e.Code == CardCsvValidationErrorCode.InvalidEnum));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 3 && e.ColumnName == "Faction" && e.Code == CardCsvValidationErrorCode.InvalidEnum));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 3 && e.ColumnName == "SubFaction" && e.Code == CardCsvValidationErrorCode.InvalidEnum));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 4 && e.ColumnName == "SubFaction" && e.Code == CardCsvValidationErrorCode.SubFactionMismatch));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 5 && e.ColumnName == "CardType" && e.Code == CardCsvValidationErrorCode.InvalidEnum));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 5 && e.ColumnName == "Rarity" && e.Code == CardCsvValidationErrorCode.InvalidEnum));
        }

        [Test]
        public void ImportFromString_OutOfRangeManaCost_ReportsManaCostOutOfRangeError()
        {
            string csv = string.Join(
                "\n",
                ValidHeader,
                "PYR_001,Negative Cost,Pyroclast,CinderwingBrood,Unit,Common,FALSE,-1,2,2,,,\"\",4,4,,,,\"tag\",Art/Cards/PYR_001",
                "PYR_002,Too Expensive,Pyroclast,CinderwingBrood,Unit,Legendary,FALSE,11,8,8,,,\"\",10,10,,,,\"tag\",Art/Cards/PYR_002",
                "PYR_003,Not An Int,Pyroclast,CinderwingBrood,Unit,Common,FALSE,three,2,2,,,\"\",4,4,,,,\"tag\",Art/Cards/PYR_003");

            CardCsvImportResult result = _importer.ImportFromString(csv);

            Assert.IsFalse(result.IsSuccess);
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 2 && e.ColumnName == "ManaCost" && e.Code == CardCsvValidationErrorCode.ManaCostOutOfRange));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 3 && e.ColumnName == "ManaCost" && e.Code == CardCsvValidationErrorCode.ManaCostOutOfRange));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 4 && e.ColumnName == "ManaCost" && e.Code == CardCsvValidationErrorCode.InvalidInteger));
        }

        [Test]
        public void ImportFromString_MalformedKeywordsPipeListsAndNonUnitEvoData_ReportsErrors()
        {
            string csv = string.Join(
                "\n",
                ValidHeader,
                "SYL_001,Bad Keywords,Sylvan,FaeZephyr,Unit,Common,FALSE,2,2,2,Flying|Ward||Ward,OnPlay:Draw(1)|,\"\",4,4,,,,\"tag\",Art/Cards/SYL_001",
                "SYL_002,Unit Countdown,Sylvan,FaeZephyr,Unit,Common,FALSE,2,2,2,Countdown 2,,\"\",4,4,,,,\"tag\",Art/Cards/SYL_002",
                "SYL_003,Evolved Spell,Sylvan,FaeZephyr,Spell,Rare,FALSE,3,0,0,,OnPlay:Draw(1),\"Draw 1.\",2,2,Haste,OnEvolve:Draw(1),\"Illegal evo\",\"tag\",Art/Cards/SYL_003");

            CardCsvImportResult result = _importer.ImportFromString(csv);

            Assert.IsFalse(result.IsSuccess);
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 2 && e.Code == CardCsvValidationErrorCode.InvalidKeyword));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 2 && e.Code == CardCsvValidationErrorCode.DuplicateKeyword));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 2 && e.Code == CardCsvValidationErrorCode.InvalidEffectScript));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 3 && e.Code == CardCsvValidationErrorCode.InvalidKeyword));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 4 && e.ColumnName == "EvoAttack" && e.Code == CardCsvValidationErrorCode.NonUnitHasEvolvedData));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 4 && e.ColumnName == "EvoKeywords" && e.Code == CardCsvValidationErrorCode.NonUnitHasEvolvedData));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 4 && e.ColumnName == "EvoEffectScript" && e.Code == CardCsvValidationErrorCode.NonUnitHasEvolvedData));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 4 && e.ColumnName == "EvoCardText" && e.Code == CardCsvValidationErrorCode.NonUnitHasEvolvedData));
        }

        [Test]
        public void ImportFromString_TokenIdFormatAndBooleanValidation_ReportsErrors()
        {
            string csv = string.Join(
                "\n",
                ValidHeader,
                "SOL_010,Token Without T,Solara,Universal,Unit,Common,TRUE,1,1,1,,,\"\",3,3,,,,\"tag\",Art/Cards/SOL_010",
                "SOL_T02,Collectible With T,Solara,Universal,Unit,Common,FALSE,1,1,1,,,\"\",3,3,,,,\"tag\",Art/Cards/SOL_T02",
                "UMB_001,Wrong Faction Prefix,Solara,Universal,Unit,Common,FALSE,1,1,1,,,\"\",3,3,,,,\"tag\",Art/Cards/UMB_001",
                "SOL_011,Lowercase Bool,Solara,Universal,Unit,Common,false,1,1,1,,,\"\",3,3,,,,\"tag\",Art/Cards/SOL_011");

            CardCsvImportResult result = _importer.ImportFromString(csv);

            Assert.IsFalse(result.IsSuccess);
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 2 && e.Code == CardCsvValidationErrorCode.InvalidCardIdFormat));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 3 && e.Code == CardCsvValidationErrorCode.InvalidCardIdFormat));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 4 && e.Code == CardCsvValidationErrorCode.InvalidCardIdFormat));
            Assert.IsTrue(result.Errors.Any(e => e.LineNumber == 5 && e.Code == CardCsvValidationErrorCode.InvalidBoolean));
        }

        [Test]
        public void ImportFromString_HeaderErrorsAndRfc4180SyntaxErrors_AreDetected()
        {
            // Wrong header column name
            string badHeaderCsv = ValidHeader.Replace("ManaCost", "Cost") + "\n";
            CardCsvImportResult headerResult = _importer.ImportFromString(badHeaderCsv);
            Assert.IsFalse(headerResult.IsSuccess);
            Assert.IsTrue(headerResult.Errors.Any(e => e.Code == CardCsvValidationErrorCode.InvalidHeader));

            // Unclosed quoted field
            string unclosedQuoteCsv = ValidHeader + "\nSOL_001,Captain,Solara,Universal,Unit,Common,FALSE,2,2,2,,,\"unclosed text";
            CardCsvImportResult quoteResult = _importer.ImportFromString(unclosedQuoteCsv);
            Assert.IsFalse(quoteResult.IsSuccess);
            Assert.IsTrue(quoteResult.Errors.Any(e => e.Code == CardCsvValidationErrorCode.CsvSyntaxError));

            // Trailing characters after closing quote
            string badTrailingQuoteCsv = ValidHeader + "\nSOL_001,\"Captain\"extra,Solara,Universal,Unit,Common,FALSE,2,2,2,,,\"\",4,4,,,,\"tag\",Art/Cards/SOL_001";
            CardCsvImportResult trailingResult = _importer.ImportFromString(badTrailingQuoteCsv);
            Assert.IsFalse(trailingResult.IsSuccess);
            Assert.IsTrue(trailingResult.Errors.Any(e => e.Code == CardCsvValidationErrorCode.CsvSyntaxError));

            // Unquoted comma in DSL argument breaks 20-column schema
            string unquotedCommaCsv = ValidHeader + "\nSOL_001,Captain,Solara,Universal,Unit,Common,FALSE,2,2,2,,OnPlay:Summon(SOL_T01,1),\"\",4,4,,,,\"tag\",Art/Cards/SOL_001";
            CardCsvImportResult columnCountResult = _importer.ImportFromString(unquotedCommaCsv);
            Assert.IsFalse(columnCountResult.IsSuccess);
            Assert.IsTrue(columnCountResult.Errors.Any(e => e.Code == CardCsvValidationErrorCode.InvalidColumnCount));
        }

        [Test]
        public void ImportFromFile_ReadsUtf8FileFromDiskAndHandlesMissingFile()
        {
            string missingPath = Path.Combine(Path.GetTempPath(), "aethercrown_nonexistent_" + Guid.NewGuid().ToString("N") + ".csv");
            CardCsvImportResult missingResult = _importer.ImportFromFile(missingPath);
            Assert.IsFalse(missingResult.IsSuccess);
            Assert.IsTrue(missingResult.Errors.Any(e => e.Code == CardCsvValidationErrorCode.FileNotFound));

            string tempFile = Path.Combine(Path.GetTempPath(), "aethercrown_test_" + Guid.NewGuid().ToString("N") + ".csv");
            try
            {
                string csv = ValidHeader + "\n" +
                    "NEU_004,Crossroads Scout,Neutral,Universal,Unit,Common,FALSE,2,2,2,Rush,,\"Rush.\",4,4,Rush,,\"Rush.\",\"traveling scout\",Art/Cards/NEU_004\n";
                File.WriteAllText(tempFile, csv, new UTF8Encoding(false));

                CardCsvImportResult fileResult = _importer.ImportFromFile(tempFile);
                Assert.IsTrue(fileResult.IsSuccess, FormatErrors(fileResult));
                Assert.AreEqual(1, fileResult.Cards.Count);
                Assert.AreEqual("NEU_004", fileResult.Cards[0].CardId);
                // Already has Rush in EvoKeywords -> EffectiveEvolvedKeywords must not duplicate Rush.
                Assert.AreEqual(1, fileResult.Cards[0].EffectiveEvolvedKeywords.Count);
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
        }

        [Test]
        public void CardData_IsDeeplyImmutableAgainstExternalListMutations()
        {
            var baseKeywords = new List<KeywordEntry> { new KeywordEntry(CardKeyword.Ward) };
            var baseScripts = new List<string> { "OnPlay:Draw(1)" };
            var evoKeywords = new List<KeywordEntry> { new KeywordEntry(CardKeyword.Ward), new KeywordEntry(CardKeyword.Barrier) };
            var evoScripts = new List<string> { "OnEvolve:BuffAllAllies(1,1)" };

            var card = new CardData(
                "SOL_001",
                "Dawnblade Captain",
                Faction.Solara,
                SubFaction.DawnbladeVanguard,
                CardType.Unit,
                Rarity.Rare,
                false,
                3,
                new CardStateData(2, 3, baseKeywords, baseScripts, "Base"),
                new CardStateData(4, 5, evoKeywords, evoScripts, "Evo"),
                "paladin",
                "Art/Cards/SOL_001");

            baseKeywords.Clear();
            baseScripts.Clear();
            evoKeywords.Clear();
            evoScripts.Clear();

            Assert.AreEqual(1, card.BaseKeywords.Count);
            Assert.AreEqual(1, card.BaseEffectScripts.Count);
            Assert.AreEqual(2, card.EvoKeywords.Count);
            Assert.AreEqual(1, card.EvoEffectScripts.Count);
        }

        private static string FormatErrors(CardCsvImportResult result)
        {
            return string.Join(Environment.NewLine, result.Errors.Select(e => e.ToString()));
        }
    }
}
