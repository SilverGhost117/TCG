using System;
using System.Collections.Generic;
using System.IO;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Deck;
using Aethercrown.Core.Import;
using Aethercrown.Unity.Economy;
using NUnit.Framework;

namespace Aethercrown.Tests.Economy
{
    [TestFixture]
    public sealed class PackEconomyAndPityTests
    {
        private CardDatabase _db;
        private PackOpeningService _service;

        [SetUp]
        public void SetUp()
        {
            _db = LoadMasterDatabase();
            _service = new PackOpeningService(_db, PackEconomyConfig.Baseline);
        }

        [Test]
        public void OpenPack_Seeded5CardRolls_GuaranteesRarePlusSlot5AndNeverPullsTokens()
        {
            var accountA = new PlayerCollectionState("ACCT_A", initialUnopenedPacks: 100);
            var accountB = new PlayerCollectionState("ACCT_B", initialUnopenedPacks: 1);

            PackOpeningResult seededA = _service.OpenPack(accountA, authoritativePackSeed: 20261224UL);
            PackOpeningResult seededB = _service.OpenPack(accountB, authoritativePackSeed: 20261224UL);

            Assert.IsTrue(seededA.IsSuccess);
            Assert.AreEqual(5, seededA.Pulls.Count);
            Assert.AreEqual(5, seededB.Pulls.Count);
            for (int i = 0; i < 5; i++)
            {
                Assert.AreEqual(seededA.Pulls[i].Card.CardId, seededB.Pulls[i].Card.CardId);
            }

            // Open remaining 99 packs and assert Slot 5 is ALWAYS Rare+ and zero tokens ever appear.
            for (int p = 0; p < 99; p++)
            {
                PackOpeningResult res = _service.OpenPack(accountA);
                Assert.IsTrue(res.IsSuccess);
                Assert.AreEqual(5, res.Pulls.Count);
                Assert.IsTrue(res.Pulls[4].Card.Rarity >= Rarity.Rare, "Slot 5 must always be Rare or higher.");
                for (int s = 0; s < 5; s++)
                {
                    Assert.IsFalse(res.Pulls[s].Card.IsToken, "Tokens must never appear in packs.");
                }
            }

            Assert.AreEqual(0, accountA.UnopenedPackCount);
            Assert.AreEqual(100, accountA.TotalPacksOpened);
        }

        [Test]
        public void PityTimers_EpicAt10_LegendaryAt30_AndDualPityPreservesEpicCounter()
        {
            // Find a deterministic pack seed whose natural roll contains ONLY Common/Rare (no natural Epic or Legendary).
            ulong noHighRaritySeed = FindSeedWithNoNaturalEpicOrLegendary(_service);

            // 1. Epic pity triggers on 10th pack (9 prior misses).
            var epicAccount = new PlayerCollectionState("ACCT_EPIC_PITY", initialUnopenedPacks: 1);
            epicAccount.RestorePityCounters(packsSinceLastEpic: 9, packsSinceLastLegendary: 9);

            PackOpeningResult epicRes = _service.OpenPack(epicAccount, noHighRaritySeed);
            Assert.IsTrue(epicRes.IsSuccess);
            Assert.IsTrue(epicRes.EpicPityTriggered);
            Assert.IsFalse(epicRes.LegendaryPityTriggered);
            Assert.AreEqual(Rarity.Epic, epicRes.Pulls[4].Card.Rarity);
            Assert.IsTrue(epicRes.Pulls[4].UpgradedByEpicPity);
            Assert.AreEqual(0, epicAccount.PacksSinceLastEpic);
            Assert.AreEqual(10, epicAccount.PacksSinceLastLegendary);

            // 2. Dual pity collision (PacksSinceLastEpic == 9 AND PacksSinceLastLegendary == 29):
            // Per Docs/PACK_ECONOMY.md §1: Legendary takes precedence AND the Epic counter keeps its value (9),
            // so the very next pack triggers Epic pity!
            var dualAccount = new PlayerCollectionState("ACCT_DUAL_PITY", initialUnopenedPacks: 2);
            dualAccount.RestorePityCounters(packsSinceLastEpic: 9, packsSinceLastLegendary: 29);

            PackOpeningResult pack30 = _service.OpenPack(dualAccount, noHighRaritySeed);
            Assert.IsTrue(pack30.IsSuccess);
            Assert.IsTrue(pack30.LegendaryPityTriggered);
            Assert.IsFalse(pack30.EpicPityTriggered);
            Assert.AreEqual(Rarity.Legendary, pack30.Pulls[4].Card.Rarity);
            Assert.IsTrue(pack30.Pulls[4].UpgradedByLegendaryPity);
            Assert.AreEqual(0, dualAccount.PacksSinceLastLegendary);
            Assert.AreEqual(9, dualAccount.PacksSinceLastEpic, "Epic pity counter must retain its value when Legendary takes precedence.");

            PackOpeningResult pack31 = _service.OpenPack(dualAccount, noHighRaritySeed);
            Assert.IsTrue(pack31.IsSuccess);
            Assert.IsTrue(pack31.EpicPityTriggered, "Next pack after dual-pity collision must fire deferred Epic pity.");
            Assert.AreEqual(Rarity.Epic, pack31.Pulls[4].Card.Rarity);
            Assert.AreEqual(0, dualAccount.PacksSinceLastEpic);
            Assert.AreEqual(1, dualAccount.PacksSinceLastLegendary);
        }

        [Test]
        public void DuplicateAutoDisenchant_AndCraftByCardId_AndManualDisenchantRules_MatchPackEconomyDoc()
        {
            // Fill every collectible card to 3 copies, then open a pack -> all 5 cards must auto-disenchant to Dust!
            var fullAccount = new PlayerCollectionState("ACCT_FULL", initialUnopenedPacks: 1);
            IReadOnlyList<CardData> allCollectible = _db.GetCollectibleCards();
            for (int i = 0; i < allCollectible.Count; i++)
            {
                // Grant Dust and craft 3 copies via service for a few, or pre-fill via packs/craft.
                fullAccount.GrantDust(PackEconomyConfig.Baseline.GetCraftCost(allCollectible[i].Rarity) * 3);
                for (int c = 0; c < 3; c++)
                {
                    CraftCardResult cr = _service.CraftCardById(fullAccount, allCollectible[i].CardId);
                    Assert.IsTrue(cr.IsSuccess, cr.ErrorReason);
                }
            }

            Assert.AreEqual(0, fullAccount.DustBalance);

            PackOpeningResult dupPack = _service.OpenPack(fullAccount, authoritativePackSeed: 12345UL);
            Assert.IsTrue(dupPack.IsSuccess);
            int expectedDust = 0;
            for (int i = 0; i < 5; i++)
            {
                Assert.IsTrue(dupPack.Pulls[i].AutoDisenchanted);
                Assert.AreEqual(3, dupPack.Pulls[i].NewOwnedCount);
                expectedDust += PackEconomyConfig.Baseline.GetDisenchantDust(dupPack.Pulls[i].Card.Rarity);
            }

            Assert.AreEqual(expectedDust, dupPack.TotalDustGranted);
            Assert.AreEqual(expectedDust, fullAccount.DustBalance);

            // Crafting a token or a 4th copy must fail!
            fullAccount.GrantDust(2000);
            Assert.IsFalse(_service.CraftCardById(fullAccount, "SOL_T01").IsSuccess);
            Assert.IsFalse(_service.CraftCardById(fullAccount, "SOL_001").IsSuccess);

            // Disenchanting within 3-copy playset requires confirmBelowPlayset == true (Docs/PACK_ECONOMY.md §3).
            DisenchantCardResult unconfirmed = _service.DisenchantCard(fullAccount, "SOL_010", 1, confirmBelowPlayset: false);
            Assert.IsFalse(unconfirmed.IsSuccess);

            int dustBeforeDisenchant = fullAccount.DustBalance;
            DisenchantCardResult confirmed = _service.DisenchantCard(fullAccount, "SOL_010", 1, confirmBelowPlayset: true);
            Assert.IsTrue(confirmed.IsSuccess);
            Assert.AreEqual(400, confirmed.DustGained); // Legendary disenchant = 400 Dust
            Assert.AreEqual(2, confirmed.RemainingOwnedCount);
            Assert.AreEqual(dustBeforeDisenchant + 400, fullAccount.DustBalance);
        }

        [Test]
        public void ValidateOwnedDeck_EnforcesDeckValidatorAndCardOwnership()
        {
            var account = new PlayerCollectionState("ACCT_DECK", initialDust: 0);
            List<string> legalSolaraDeck = Build40CardSolaraDeck(_db);

            // Account owns 0 cards -> DeckValidator rules pass, but OwnedDeckValidationResult.IsPlayable == false!
            OwnedDeckValidationResult unowned = _service.ValidateOwnedDeck(account, Faction.Solara, legalSolaraDeck);
            Assert.IsTrue(unowned.DeckRulesResult.IsValid);
            Assert.IsFalse(unowned.IsPlayable);
            Assert.IsTrue(unowned.MissingOwnedCardIds.Count > 0);

            // Craft every card in the deck
            for (int i = 0; i < legalSolaraDeck.Count; i++)
            {
                CardData card = _db.GetCard(legalSolaraDeck[i]);
                account.GrantDust(PackEconomyConfig.Baseline.GetCraftCost(card.Rarity));
                CraftCardResult cr = _service.CraftCardById(account, card.CardId);
                Assert.IsTrue(cr.IsSuccess);
            }

            OwnedDeckValidationResult playable = _service.ValidateOwnedDeck(account, Faction.Solara, legalSolaraDeck);
            Assert.IsTrue(playable.IsPlayable);
            Assert.AreEqual(0, playable.MissingOwnedCardIds.Count);

            // Adding a token breaks DeckValidator even if other cards are owned.
            var illegalTokenDeck = new List<string>(legalSolaraDeck);
            illegalTokenDeck[0] = "SOL_T01";
            OwnedDeckValidationResult tokenRes = _service.ValidateOwnedDeck(account, Faction.Solara, illegalTokenDeck);
            Assert.IsFalse(tokenRes.IsPlayable);
            Assert.IsFalse(tokenRes.DeckRulesResult.IsValid);
        }

        [Test]
        public void OddsDisclosureParser_ReadsPackEconomyMarkdownAndFormatsComplianceDisclosure()
        {
            string docPath = FindRepoFile("Docs/PACK_ECONOMY.md");
            PackOddsDisclosureData disclosure = PackOddsDisclosureData.LoadFromFileOrFallback(docPath);

            Assert.AreEqual(5, disclosure.CardsPerPack);
            Assert.AreEqual(70, disclosure.Slots1To4.CommonPercent);
            Assert.AreEqual(22, disclosure.Slots1To4.RarePercent);
            Assert.AreEqual(6, disclosure.Slots1To4.EpicPercent);
            Assert.AreEqual(2, disclosure.Slots1To4.LegendaryPercent);

            Assert.AreEqual(0, disclosure.Slot5RarePlus.CommonPercent);
            Assert.AreEqual(76, disclosure.Slot5RarePlus.RarePercent);
            Assert.AreEqual(18, disclosure.Slot5RarePlus.EpicPercent);
            Assert.AreEqual(6, disclosure.Slot5RarePlus.LegendaryPercent);

            Assert.AreEqual(10, disclosure.EpicPityThreshold);
            Assert.AreEqual(30, disclosure.LegendaryPityThreshold);

            string formatted = disclosure.FormatPlayerFacingDisclosure(4, 12);
            Assert.IsTrue(formatted.Contains("70% Common"));
            Assert.IsTrue(formatted.Contains("76% Rare"));
            Assert.IsTrue(formatted.Contains("4/10"));
            Assert.IsTrue(formatted.Contains("12/30"));
        }

        private static ulong FindSeedWithNoNaturalEpicOrLegendary(PackOpeningService service)
        {
            for (ulong seed = 1UL; seed < 500UL; seed++)
            {
                var probe = new PlayerCollectionState("PROBE", initialUnopenedPacks: 1);
                PackOpeningResult res = service.OpenPack(probe, seed);
                bool hasHigh = false;
                for (int i = 0; i < res.Pulls.Count; i++)
                {
                    if (res.Pulls[i].Card.Rarity >= Rarity.Epic)
                    {
                        hasHigh = true;
                        break;
                    }
                }

                if (!hasHigh)
                {
                    return seed;
                }
            }

            throw new InvalidOperationException("Failed to find a Common/Rare-only pack seed.");
        }

        private static CardDatabase LoadMasterDatabase()
        {
            string csvPath = FindRepoFile("Docs/CARD_DATABASE.csv");
            CardCsvImportResult res = new CardCsvImporter().ImportFromFile(csvPath);
            Assert.IsTrue(res.IsSuccess);
            return res.BuildDatabase();
        }

        private static string FindRepoFile(string relativePath)
        {
            string dir = Directory.GetCurrentDirectory();
            for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
            {
                string candidate = Path.Combine(dir, relativePath);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent != null ? parent.FullName : null;
            }

            string fallback = Path.Combine("/home/antigravity/SilverGhost117/TCG", relativePath);
            if (File.Exists(fallback))
            {
                return fallback;
            }

            throw new FileNotFoundException("Could not locate " + relativePath);
        }

        private static List<string> Build40CardSolaraDeck(CardDatabase db)
        {
            var deck = new List<string>(40);
            IReadOnlyList<CardData> solara = db.GetByFaction(Faction.Solara, includeTokens: false);
            for (int i = 0; i < solara.Count && deck.Count < 30; i++)
            {
                for (int c = 0; c < 3 && deck.Count < 30; c++)
                {
                    deck.Add(solara[i].CardId);
                }
            }

            IReadOnlyList<CardData> neutral = db.GetByFaction(Faction.Neutral, includeTokens: false);
            for (int i = 0; i < neutral.Count && deck.Count < 40; i++)
            {
                for (int c = 0; c < 3 && deck.Count < 40; c++)
                {
                    deck.Add(neutral[i].CardId);
                }
            }

            return deck;
        }
    }
}
