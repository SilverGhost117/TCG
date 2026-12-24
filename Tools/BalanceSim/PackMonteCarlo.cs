using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Import;
using Aethercrown.Core.Random;

namespace Aethercrown.BalanceSim
{
    /// <summary>
    /// Monte Carlo pack-economy simulation (Docs/PACK_ECONOMY.md baseline).
    /// 5-card packs, no tokens, uniform within rarity, no duplicate protection
    /// in the baseline. Two 10,000-player cohorts:
    ///  - Focused: targeting one faction deck; immediately disenchants cards of
    ///    other factions and copies beyond 3, crafts missing deck copies
    ///    cheapest-first whenever dust allows.
    ///  - Collector: keeps up to 3 copies of everything, disenchants only extras,
    ///    crafts missing playset copies cheapest-first.
    /// Metrics: packs to first legal 40-card faction deck (any composition),
    /// packs to the reference starter decklist used by the balance sim, packs to
    /// a full 3-copy playset collection, and packs to a 3-copy playset of one
    /// specific card per rarity (pulls only).
    /// A "--variant tweaked" run applies the recommended rate changes so their
    /// effect is measured, not asserted.
    /// </summary>
    internal static class PackMonteCarlo
    {
        private sealed class Params
        {
            public string Name = "baseline";
            // Slot rarity weights in per-mille. Slots 1-4, then slot 5 (Rare+).
            public int[] Slot14 = { 700, 220, 60, 20 };   // C R E L
            public int[] Slot5 = { 0, 760, 180, 60 };
            public int EpicPity = 10;
            public int LegendaryPity = 30;
            public int[] Disenchant = { 5, 20, 100, 400 };
            public int[] Craft = { 40, 100, 400, 1600 };
            public bool DuplicateProtection = false;
        }

        private static int RarityIndex(Rarity r)
        {
            switch (r)
            {
                case Rarity.Common: return 0;
                case Rarity.Rare: return 1;
                case Rarity.Epic: return 2;
                default: return 3;
            }
        }

        public static int Run(string[] args)
        {
            int players = 10000;
            ulong seed = 20261224UL;
            string csvPath = null;
            string variant = "baseline";
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "--players") players = int.Parse(args[i + 1], CultureInfo.InvariantCulture);
                if (args[i] == "--seed") seed = ulong.Parse(args[i + 1], CultureInfo.InvariantCulture);
                if (args[i] == "--csv") csvPath = args[i + 1];
                if (args[i] == "--variant") variant = args[i + 1];
            }
            if (csvPath == null)
            {
                csvPath = File.Exists("Docs/CARD_DATABASE.csv") ? "Docs/CARD_DATABASE.csv"
                    : "../../Docs/CARD_DATABASE.csv";
            }
            CardCsvImportResult import = new CardCsvImporter().ImportFromFile(csvPath);
            if (!import.IsSuccess)
            {
                Console.Error.WriteLine("CSV import failed");
                return 1;
            }
            CardDatabase db = import.BuildDatabase();
            var pool = new List<CardData>(db.GetCollectibleCards());
            var byRarity = new List<CardData>[4];
            for (int i = 0; i < 4; i++) byRarity[i] = new List<CardData>();
            foreach (CardData c in pool) byRarity[RarityIndex(c.Rarity)].Add(c);
            Console.WriteLine("Pool: " + pool.Count + " collectible (C" + byRarity[0].Count
                + " R" + byRarity[1].Count + " E" + byRarity[2].Count + " L" + byRarity[3].Count + ")");

            var p = new Params();
            if (variant == "tweaked")
            {
                // Recommended changes measured in Docs/PACK_ECONOMY.md:
                // duplicate protection + cheaper Epic/Legendary crafting.
                p.Name = "tweaked";
                p.DuplicateProtection = true;
                p.Craft = new[] { 40, 100, 200, 800 };
            }
            Console.WriteLine("Variant: " + p.Name + ", players per cohort: " + players + ", seed: " + seed);

            // Reference decklist: Solara recipe from the balance sim (rarity shape is
            // identical for Solara/Umbral/Pyroclast; Sylvan/Astral swap one Rare for a Common).
            Dictionary<string, int> referenceDeck = new Dictionary<string, int>();
            foreach (string id in Program.BuildStarterDeck(db, Faction.Solara))
            {
                referenceDeck.TryGetValue(id, out int n);
                referenceDeck[id] = n + 1;
            }

            RunCohort("focused", players, seed, p, pool, byRarity, referenceDeck, focused: true);
            RunCohort("collector", players, seed + 999983UL, p, pool, byRarity, referenceDeck, focused: false);
            return 0;
        }

        private static void RunCohort(string name, int players, ulong seed, Params p,
            List<CardData> pool, List<CardData>[] byRarity,
            Dictionary<string, int> referenceDeck, bool focused)
        {
            var legalDeck = new List<int>();
            var refDeck = new List<int>();
            var fullPlayset = new List<int>();
            var specificPlayset = new List<int>[4];
            for (int i = 0; i < 4; i++) specificPlayset[i] = new List<int>();
            long totalDustEarned = 0;
            int capped = 0;

            for (int player = 0; player < players; player++)
            {
                var rng = new Xoshiro256StarStarRandom(seed + (ulong)(player * 2654435761u));
                var owned = new Dictionary<string, int>();
                long dust = 0;
                int packsSinceEpic = 0, packsSinceLegendary = 0;
                int legalAt = -1, refAt = -1, fullAt = -1;
                var specificAt = new[] { -1, -1, -1, -1 };
                // One tracked specific card per rarity (first in pool order).
                string[] tracked = { byRarity[0][0].CardId, byRarity[1][0].CardId,
                                     byRarity[2][0].CardId, byRarity[3][0].CardId };
                var trackedCopies = new int[4];

                for (int pack = 1; pack <= 3000; pack++)
                {
                    List<CardData> opened = OpenPack(rng, p, byRarity, owned,
                        ref packsSinceEpic, ref packsSinceLegendary);
                    foreach (CardData card in opened)
                    {
                        for (int r = 0; r < 4; r++)
                            if (card.CardId == tracked[r] && trackedCopies[r] < 3) trackedCopies[r]++;
                        bool eligible = card.Faction == Faction.Solara || card.Faction == Faction.Neutral;
                        owned.TryGetValue(card.CardId, out int have);
                        if (focused && !eligible)
                        {
                            dust += p.Disenchant[RarityIndex(card.Rarity)];
                            totalDustEarned += p.Disenchant[RarityIndex(card.Rarity)];
                        }
                        else if (have >= 3)
                        {
                            dust += p.Disenchant[RarityIndex(card.Rarity)];
                            totalDustEarned += p.Disenchant[RarityIndex(card.Rarity)];
                        }
                        else
                        {
                            owned[card.CardId] = have + 1;
                        }
                    }

                    // Crafting: cheapest missing copies first.
                    dust = CraftMissing(p, pool, owned, referenceDeck, dust, focused,
                                        legalAt >= 0, refAt >= 0);

                    if (legalAt < 0 && EligibleCopies(pool, owned) >= 40) legalAt = pack;
                    if (refAt < 0 && HasDeck(owned, referenceDeck)) refAt = pack;
                    if (fullAt < 0 && EligibleCopies(pool, owned, allFactions: true) >= pool.Count * 3) fullAt = pack;
                    for (int r = 0; r < 4; r++)
                    {
                        owned.TryGetValue(tracked[r], out int trackedOwned);
                        if (specificAt[r] < 0 && (trackedCopies[r] >= 3 || trackedOwned >= 3))
                            specificAt[r] = pack;
                    }

                    bool done = focused
                        ? (legalAt >= 0 && refAt >= 0)
                        : (fullAt >= 0);
                    if (done && specificAt[0] >= 0 && specificAt[1] >= 0
                        && specificAt[2] >= 0 && specificAt[3] >= 0)
                    {
                        break;
                    }
                    if (pack == 3000) capped++;
                }
                if (legalAt >= 0) legalDeck.Add(legalAt);
                if (refAt >= 0) refDeck.Add(refAt);
                if (fullAt >= 0) fullPlayset.Add(fullAt);
                for (int r = 0; r < 4; r++)
                    if (specificAt[r] >= 0) specificPlayset[r].Add(specificAt[r]);
            }

            Console.WriteLine("[" + name + "] capped players: " + capped
                + ", avg dust earned per player over run: " + (totalDustEarned / Math.Max(players, 1)));
            Report("  packs to first legal 40-card faction deck", legalDeck, players);
            Report("  packs to reference starter decklist", refDeck, players);
            Report("  packs to full 3-copy playset collection (" + pool.Count + " cards)", fullPlayset, players);
            string[] rn = { "Common", "Rare", "Epic", "Legendary" };
            for (int r = 0; r < 4; r++)
                Report("  packs to 3-copy playset of one specific " + rn[r],
                       specificPlayset[r], players);
        }

        private static long CraftMissing(Params p, List<CardData> pool,
            Dictionary<string, int> owned, Dictionary<string, int> referenceDeck,
            long dust, bool focused, bool legalDone, bool refDone)
        {
            // Priority: finish the reference decklist (focused) or the full
            // collection (collector), cheapest rarity first. Before the first
            // legal deck exists, crafting cheapest eligible copies also counts
            // toward it, so the same policy serves both metrics.
            bool progress = true;
            while (progress)
            {
                progress = false;
                for (int r = 0; r < 4 && !progress; r++)
                {
                    foreach (CardData card in pool)
                    {
                        if (RarityIndex(card.Rarity) != r) continue;
                        int want;
                        if (focused)
                        {
                            if (!referenceDeck.TryGetValue(card.CardId, out want)) continue;
                        }
                        else
                        {
                            want = 3;
                        }
                        owned.TryGetValue(card.CardId, out int have);
                        if (have < want && dust >= p.Craft[r])
                        {
                            dust -= p.Craft[r];
                            owned[card.CardId] = have + 1;
                            progress = true;
                            break;
                        }
                    }
                }
            }
            return dust;
        }

        private static int EligibleCopies(List<CardData> pool, Dictionary<string, int> owned,
                                          bool allFactions = false)
        {
            int total = 0;
            foreach (CardData card in pool)
            {
                if (!allFactions && card.Faction != Faction.Solara && card.Faction != Faction.Neutral)
                    continue;
                owned.TryGetValue(card.CardId, out int have);
                total += Math.Min(have, 3);
            }
            return total;
        }

        private static bool HasDeck(Dictionary<string, int> owned, Dictionary<string, int> deck)
        {
            foreach (KeyValuePair<string, int> kv in deck)
            {
                owned.TryGetValue(kv.Key, out int have);
                if (have < kv.Value) return false;
            }
            return true;
        }

        private static List<CardData> OpenPack(Xoshiro256StarStarRandom rng, Params p,
            List<CardData>[] byRarity, Dictionary<string, int> owned,
            ref int packsSinceEpic, ref int packsSinceLegendary)
        {
            var rarities = new int[5];
            for (int slot = 0; slot < 4; slot++) rarities[slot] = RollRarity(rng, p.Slot14);
            rarities[4] = RollRarity(rng, p.Slot5);

            // Pity: the pack that reaches the threshold guarantees that rarity in
            // slot 5 (Legendary takes precedence if both trigger together).
            packsSinceEpic++;
            packsSinceLegendary++;
            bool hasEpic = Array.IndexOf(rarities, 2) >= 0;
            bool hasLegendary = Array.IndexOf(rarities, 3) >= 0;
            if (!hasLegendary && packsSinceLegendary >= p.LegendaryPity)
            {
                rarities[4] = 3;
                hasLegendary = true;
            }
            else if (!hasEpic && !hasLegendary && packsSinceEpic >= p.EpicPity)
            {
                rarities[4] = 2;
                hasEpic = true;
            }
            if (hasEpic || hasLegendary) packsSinceEpic = 0;
            if (hasLegendary) packsSinceLegendary = 0;

            var opened = new List<CardData>(5);
            foreach (int r in rarities)
            {
                List<CardData> candidates = byRarity[r];
                if (p.DuplicateProtection)
                {
                    var incomplete = new List<CardData>();
                    foreach (CardData c in candidates)
                    {
                        owned.TryGetValue(c.CardId, out int have);
                        int inPack = 0;
                        foreach (CardData o in opened) if (o.CardId == c.CardId) inPack++;
                        if (have + inPack < 3) incomplete.Add(c);
                    }
                    if (incomplete.Count > 0) candidates = incomplete;
                }
                opened.Add(candidates[rng.NextInt(0, candidates.Count)]);
            }
            return opened;
        }

        private static int RollRarity(Xoshiro256StarStarRandom rng, int[] weightsPerMille)
        {
            int roll = rng.NextInt(0, 1000);
            int acc = 0;
            for (int r = 0; r < 4; r++)
            {
                acc += weightsPerMille[r];
                if (roll < acc) return r;
            }
            return 3;
        }

        private static void Report(string label, List<int> values, int players)
        {
            if (values.Count == 0)
            {
                Console.WriteLine(label + ": not reached");
                return;
            }
            values.Sort();
            long sum = 0;
            foreach (int v in values) sum += v;
            double mean = (double)sum / values.Count;
            int median = values[values.Count / 2];
            int p90 = values[(int)(values.Count * 0.9)];
            Console.WriteLine(label + ": mean " + mean.ToString("0.0", CultureInfo.InvariantCulture)
                + ", median " + median + ", p90 " + p90
                + " (reached by " + values.Count + "/" + players + ")");
        }
    }
}
