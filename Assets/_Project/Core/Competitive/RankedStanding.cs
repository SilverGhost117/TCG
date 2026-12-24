using System;
using System.Globalization;

namespace Aethercrown.Core.Competitive
{
    /// <summary>
    /// Immutable player competitive profile holding seasonal Ranked Ladder standing,
    /// Ranked MMR, and Unranked Casual MMR.
    /// </summary>
    public sealed class RankedStanding
    {
        /// <summary>Gets the active SeasonId for this standing.</summary>
        public string SeasonId { get; }

        /// <summary>Gets the current Ranked Tier (Bronze -&gt; Aether Master).</summary>
        public RankTier Tier { get; }

        /// <summary>Gets the sub-division (3 = III, 2 = II, 1 = I for Bronze..Diamond; 0 for AetherMaster).</summary>
        public int Division { get; }

        /// <summary>Gets current League Points (0..99 in Bronze..Diamond; uncapped &gt;= 0 in AetherMaster).</summary>
        public int LeaguePoints { get; }

        /// <summary>Gets the highest <see cref="RankTier"/> reached during <see cref="SeasonId"/> (determines seasonal rewards).</summary>
        public RankTier PeakTier { get; }

        /// <summary>Gets the player's integer Ranked MMR.</summary>
        public int RankedMmr { get; }

        /// <summary>Gets the player's integer Unranked Casual MMR.</summary>
        public int CasualMmr { get; }

        /// <summary>Gets Ranked wins this season.</summary>
        public int Wins { get; }

        /// <summary>Gets Ranked losses this season.</summary>
        public int Losses { get; }

        /// <summary>Gets Ranked draws this season.</summary>
        public int Draws { get; }

        /// <summary>Gets consecutive Ranked wins currently active.</summary>
        public int WinStreak { get; }

        /// <summary>
        /// Initializes a new immutable <see cref="RankedStanding"/>.
        /// </summary>
        public RankedStanding(
            string seasonId,
            RankTier tier,
            int division,
            int leaguePoints,
            RankTier peakTier,
            int rankedMmr,
            int casualMmr,
            int wins,
            int losses,
            int draws,
            int winStreak)
        {
            if (string.IsNullOrWhiteSpace(seasonId))
            {
                throw new ArgumentException("SeasonId cannot be null or whitespace.", nameof(seasonId));
            }

            if (tier == RankTier.AetherMaster)
            {
                if (division != 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(division), "AetherMaster must use Division 0.");
                }
            }
            else if (division < 1 || division > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(division), "Divisions for Bronze..Diamond must be 1 (I), 2 (II), or 3 (III).");
            }

            if (leaguePoints < 0 || (tier != RankTier.AetherMaster && leaguePoints >= 100))
            {
                throw new ArgumentOutOfRangeException(nameof(leaguePoints), "LeaguePoints must be 0..99 below AetherMaster or >= 0 in AetherMaster.");
            }

            SeasonId = seasonId.Trim();
            Tier = tier;
            Division = division;
            LeaguePoints = leaguePoints;
            PeakTier = peakTier > tier ? peakTier : tier;
            RankedMmr = rankedMmr < MmrCalculator.MinMmr ? MmrCalculator.MinMmr : rankedMmr;
            CasualMmr = casualMmr < MmrCalculator.MinMmr ? MmrCalculator.MinMmr : casualMmr;
            Wins = wins < 0 ? 0 : wins;
            Losses = losses < 0 ? 0 : losses;
            Draws = draws < 0 ? 0 : draws;
            WinStreak = winStreak < 0 ? 0 : winStreak;
        }

        /// <summary>Creates a fresh Bronze III 0 LP standing for a new player in <paramref name="seasonId"/>.</summary>
        public static RankedStanding CreateInitial(string seasonId)
        {
            return new RankedStanding(
                seasonId,
                RankTier.Bronze,
                3,
                0,
                RankTier.Bronze,
                MmrCalculator.DefaultStartingMmr,
                MmrCalculator.DefaultStartingMmr,
                0,
                0,
                0,
                0);
        }

        /// <summary>
        /// Computes a monotonic integer score suitable for deterministic leaderboard sorting.
        /// Bronze III 0 LP = 0; Aether Master 0 LP = 1500+.
        /// </summary>
        public int GetAbsoluteLadderPoints()
        {
            if (Tier == RankTier.AetherMaster)
            {
                return 1500 + LeaguePoints;
            }

            int tierBase = (int)Tier * 300;
            int divisionBase = (3 - Division) * 100;
            return tierBase + divisionBase + LeaguePoints;
        }

        /// <inheritdoc />
        public override string ToString()
        {
            if (Tier == RankTier.AetherMaster)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "[{0}] Aether Master ({1} LP, MMR {2})",
                    SeasonId,
                    LeaguePoints,
                    RankedMmr);
            }

            string roman = Division == 3 ? "III" : (Division == 2 ? "II" : "I");
            return string.Format(
                CultureInfo.InvariantCulture,
                "[{0}] {1} {2} ({3} LP, MMR {4})",
                SeasonId,
                Tier,
                roman,
                LeaguePoints,
                RankedMmr);
        }
    }
}
