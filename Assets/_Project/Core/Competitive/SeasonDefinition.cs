using System;
using System.Collections.Generic;
using Aethercrown.Core.Deck;

namespace Aethercrown.Core.Competitive
{
    /// <summary>
    /// Immutable end-of-season reward package granted for reaching a <see cref="RankTier"/> peak.
    /// </summary>
    public sealed class SeasonReward
    {
        /// <summary>Gets the peak tier required to unlock this reward.</summary>
        public RankTier RequiredPeakTier { get; }

        /// <summary>Gets the Gold currency granted.</summary>
        public int GoldAmount { get; }

        /// <summary>Gets the Aether Dust crafting currency granted.</summary>
        public int AetherDustAmount { get; }

        /// <summary>Gets the number of seasonal booster packs granted.</summary>
        public int CardPackCount { get; }

        /// <summary>Gets an optional exclusive card back / title cosmetic ID.</summary>
        public string ExclusiveCosmeticId { get; }

        /// <summary>
        /// Initializes a new immutable <see cref="SeasonReward"/>.
        /// </summary>
        public SeasonReward(
            RankTier requiredPeakTier,
            int goldAmount,
            int aetherDustAmount,
            int cardPackCount,
            string exclusiveCosmeticId = "")
        {
            RequiredPeakTier = requiredPeakTier;
            GoldAmount = goldAmount < 0 ? 0 : goldAmount;
            AetherDustAmount = aetherDustAmount < 0 ? 0 : aetherDustAmount;
            CardPackCount = cardPackCount < 0 ? 0 : cardPackCount;
            ExclusiveCosmeticId = exclusiveCosmeticId ?? string.Empty;
        }
    }

    /// <summary>
    /// Immutable definition of a competitive season, including its <see cref="SeasonId"/>,
    /// Standard <see cref="CardSetAllowlist"/>, and Bronze-through-Aether-Master seasonal reward table.
    /// </summary>
    public sealed class SeasonDefinition
    {
        private readonly SeasonReward[] _tierRewards;

        /// <summary>Gets the unique seasonal identifier (e.g., "2026-S1").</summary>
        public string SeasonId { get; }

        /// <summary>Gets the display title of the season.</summary>
        public string DisplayName { get; }

        /// <summary>Gets the Standard Ranked set-rotation allowlist for this season.</summary>
        public CardSetAllowlist StandardAllowlist { get; }

        /// <summary>Gets the configured seasonal reward tiers.</summary>
        public IReadOnlyList<SeasonReward> TierRewards { get; }

        /// <summary>
        /// Initializes a new immutable <see cref="SeasonDefinition"/>.
        /// </summary>
        public SeasonDefinition(
            string seasonId,
            string displayName,
            CardSetAllowlist standardAllowlist,
            IReadOnlyList<SeasonReward> tierRewards)
        {
            if (string.IsNullOrWhiteSpace(seasonId))
            {
                throw new ArgumentException("SeasonId cannot be null or whitespace.", nameof(seasonId));
            }

            SeasonId = seasonId.Trim();
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? SeasonId : displayName.Trim();
            StandardAllowlist = standardAllowlist ?? throw new ArgumentNullException(nameof(standardAllowlist));

            if (tierRewards == null || tierRewards.Count == 0)
            {
                _tierRewards = CreateDefaultRewards(SeasonId);
            }
            else
            {
                _tierRewards = new SeasonReward[tierRewards.Count];
                for (int i = 0; i < tierRewards.Count; i++)
                {
                    _tierRewards[i] = tierRewards[i] ?? throw new ArgumentException("TierRewards cannot contain null.", nameof(tierRewards));
                }
            }

            TierRewards = Array.AsReadOnly(_tierRewards);
        }

        /// <summary>
        /// Returns all seasonal rewards unlocked by achieving <paramref name="peakTier"/> (cumulative up to peak tier).
        /// </summary>
        public IReadOnlyList<SeasonReward> GetUnlockedRewards(RankTier peakTier)
        {
            var unlocked = new List<SeasonReward>(_tierRewards.Length);
            for (int i = 0; i < _tierRewards.Length; i++)
            {
                if (_tierRewards[i].RequiredPeakTier <= peakTier)
                {
                    unlocked.Add(_tierRewards[i]);
                }
            }

            return unlocked.AsReadOnly();
        }

        /// <summary>Creates the standard Bronze -&gt; Aether Master seasonal reward table.</summary>
        public static SeasonReward[] CreateDefaultRewards(string seasonId)
        {
            string tag = string.IsNullOrWhiteSpace(seasonId) ? "SEASON" : seasonId.Trim();
            return new[]
            {
                new SeasonReward(RankTier.Bronze, 200, 100, 1, string.Empty),
                new SeasonReward(RankTier.Silver, 400, 250, 2, string.Empty),
                new SeasonReward(RankTier.Gold, 600, 400, 3, tag + "_CARDBACK_GOLD"),
                new SeasonReward(RankTier.Platinum, 800, 600, 4, string.Empty),
                new SeasonReward(RankTier.Diamond, 1200, 900, 6, tag + "_EMBLEM_DIAMOND"),
                new SeasonReward(RankTier.AetherMaster, 2000, 1500, 10, tag + "_TITLE_AETHER_MASTER")
            };
        }
    }
}
