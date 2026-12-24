using System;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Deck;

namespace Aethercrown.Unity.Economy
{
    /// <summary>
    /// Immutable economy rules matching Docs/PACK_ECONOMY.md (baseline v1.0 and measured §4 tweaked variant).
    /// Uses integer per-mille weights (summing to 1000) and integer Dust/Gold values for cross-platform determinism.
    /// </summary>
    public sealed class PackEconomyConfig
    {
        /// <summary>Number of cards granted per opened pack.</summary>
        public const int DefaultCardsPerPack = 5;

        /// <summary>Baseline Gold price per pack (Docs/PACK_ECONOMY.md §5).</summary>
        public const int DefaultPackGoldCost = 100;

        /// <summary>Approved baseline v1.0 configuration from Docs/PACK_ECONOMY.md §1 &amp; §3.</summary>
        public static readonly PackEconomyConfig Baseline = new PackEconomyConfig(
            configName: "Baseline",
            cardsPerPack: DefaultCardsPerPack,
            slot1To4WeightsPerMille: new[] { 700, 220, 60, 20 },
            slot5WeightsPerMille: new[] { 0, 760, 180, 60 },
            epicPityThreshold: 10,
            legendaryPityThreshold: 30,
            disenchantDustByRarity: new[] { 5, 20, 100, 400 },
            craftDustByRarity: new[] { 40, 100, 400, 1600 },
            duplicateProtection: false,
            packGoldCost: DefaultPackGoldCost);

        /// <summary>Measured §4 tweaked variant (duplicate protection + 200 Epic / 800 Legendary craft costs).</summary>
        public static readonly PackEconomyConfig Tweaked = new PackEconomyConfig(
            configName: "Tweaked",
            cardsPerPack: DefaultCardsPerPack,
            slot1To4WeightsPerMille: new[] { 700, 220, 60, 20 },
            slot5WeightsPerMille: new[] { 0, 760, 180, 60 },
            epicPityThreshold: 10,
            legendaryPityThreshold: 30,
            disenchantDustByRarity: new[] { 5, 20, 100, 400 },
            craftDustByRarity: new[] { 40, 100, 200, 800 },
            duplicateProtection: true,
            packGoldCost: DefaultPackGoldCost);

        private readonly int[] _slot1To4WeightsPerMille;
        private readonly int[] _slot5WeightsPerMille;
        private readonly int[] _disenchantDustByRarity;
        private readonly int[] _craftDustByRarity;

        /// <summary>Gets the configuration profile name.</summary>
        public string ConfigName { get; }

        /// <summary>Gets the number of cards per pack (5).</summary>
        public int CardsPerPack { get; }

        /// <summary>Gets the Epic pity threshold in packs (10 = guaranteed Epic on 10th pack after 9 misses).</summary>
        public int EpicPityThreshold { get; }

        /// <summary>Gets the Legendary pity threshold in packs (30 = guaranteed Legendary on 30th pack after 29 misses).</summary>
        public int LegendaryPityThreshold { get; }

        /// <summary>Gets whether duplicate protection avoids rolling 4th+ copies while incomplete cards exist in that rarity.</summary>
        public bool DuplicateProtection { get; }

        /// <summary>Gets the earned Gold cost per pack.</summary>
        public int PackGoldCost { get; }

        /// <summary>Gets the maximum playset copy count (3, matching DeckRules.MaxCopiesPerCard).</summary>
        public int MaxPlaysetCopies => DeckRules.MaxCopiesPerCard;

        /// <summary>Initializes a new <see cref="PackEconomyConfig"/>.</summary>
        public PackEconomyConfig(
            string configName,
            int cardsPerPack,
            int[] slot1To4WeightsPerMille,
            int[] slot5WeightsPerMille,
            int epicPityThreshold,
            int legendaryPityThreshold,
            int[] disenchantDustByRarity,
            int[] craftDustByRarity,
            bool duplicateProtection,
            int packGoldCost)
        {
            if (cardsPerPack < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(cardsPerPack), "CardsPerPack must be >= 1.");
            }

            ValidateWeightTable(slot1To4WeightsPerMille, nameof(slot1To4WeightsPerMille));
            ValidateWeightTable(slot5WeightsPerMille, nameof(slot5WeightsPerMille));
            ValidateDustTable(disenchantDustByRarity, nameof(disenchantDustByRarity));
            ValidateDustTable(craftDustByRarity, nameof(craftDustByRarity));

            if (epicPityThreshold < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(epicPityThreshold), "EpicPityThreshold must be >= 1.");
            }

            if (legendaryPityThreshold < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(legendaryPityThreshold), "LegendaryPityThreshold must be >= 1.");
            }

            ConfigName = string.IsNullOrWhiteSpace(configName) ? "Custom" : configName.Trim();
            CardsPerPack = cardsPerPack;
            _slot1To4WeightsPerMille = Copy4(slot1To4WeightsPerMille);
            _slot5WeightsPerMille = Copy4(slot5WeightsPerMille);
            _disenchantDustByRarity = Copy4(disenchantDustByRarity);
            _craftDustByRarity = Copy4(craftDustByRarity);
            EpicPityThreshold = epicPityThreshold;
            LegendaryPityThreshold = legendaryPityThreshold;
            DuplicateProtection = duplicateProtection;
            PackGoldCost = packGoldCost < 0 ? 0 : packGoldCost;
        }

        /// <summary>Gets the per-mille drop weight (0..1000) for Slots 1..4 of the given rarity.</summary>
        public int GetSlot1To4WeightPerMille(Rarity rarity) => _slot1To4WeightsPerMille[RarityToIndex(rarity)];

        /// <summary>Gets the per-mille drop weight (0..1000) for Slot 5 (Rare+) of the given rarity.</summary>
        public int GetSlot5WeightPerMille(Rarity rarity) => _slot5WeightsPerMille[RarityToIndex(rarity)];

        /// <summary>Gets the Dust yield when disenchanting a card of the given rarity.</summary>
        public int GetDisenchantDust(Rarity rarity) => _disenchantDustByRarity[RarityToIndex(rarity)];

        /// <summary>Gets the Dust cost to craft a card of the given rarity.</summary>
        public int GetCraftCost(Rarity rarity) => _craftDustByRarity[RarityToIndex(rarity)];

        internal static int RarityToIndex(Rarity rarity)
        {
            switch (rarity)
            {
                case Rarity.Common: return 0;
                case Rarity.Rare: return 1;
                case Rarity.Epic: return 2;
                case Rarity.Legendary: return 3;
                default: throw new ArgumentOutOfRangeException(nameof(rarity), rarity, "Unknown Rarity.");
            }
        }

        private static void ValidateWeightTable(int[] weights, string paramName)
        {
            if (weights == null || weights.Length != 4)
            {
                throw new ArgumentException("Rarity weight table must have exactly 4 entries (Common, Rare, Epic, Legendary).", paramName);
            }

            int sum = 0;
            for (int i = 0; i < 4; i++)
            {
                if (weights[i] < 0)
                {
                    throw new ArgumentOutOfRangeException(paramName, "Rarity weights cannot be negative.");
                }

                sum += weights[i];
            }

            if (sum != 1000)
            {
                throw new ArgumentException("Rarity per-mille weights must sum to exactly 1000.", paramName);
            }
        }

        private static void ValidateDustTable(int[] table, string paramName)
        {
            if (table == null || table.Length != 4)
            {
                throw new ArgumentException("Dust table must have exactly 4 entries (Common, Rare, Epic, Legendary).", paramName);
            }

            for (int i = 0; i < 4; i++)
            {
                if (table[i] < 0)
                {
                    throw new ArgumentOutOfRangeException(paramName, "Dust values cannot be negative.");
                }
            }
        }

        private static int[] Copy4(int[] src)
        {
            return new[] { src[0], src[1], src[2], src[3] };
        }
    }
}
