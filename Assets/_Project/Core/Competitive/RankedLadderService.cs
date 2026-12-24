using System;
using System.Collections.Generic;

namespace Aethercrown.Core.Competitive
{
    /// <summary>
    /// Extensible hook controlling how a player's Ranked standing and MMR soft-reset between seasons.
    /// </summary>
    public interface ISeasonSoftResetPolicy
    {
        /// <summary>
        /// Computes the new-season starting <see cref="RankedStanding"/> from the previous season's final standing.
        /// </summary>
        RankedStanding ComputeResetStanding(RankedStanding previousStanding, string newSeasonId);
    }

    /// <summary>
    /// Default Aethercrown seasonal soft-reset policy (pure integer math):
    /// pulls Ranked MMR halfway toward 1200, preserves Casual MMR, drops Rank Tier by 1..2 tiers,
    /// and resets seasonal win/loss/streak counters.
    /// </summary>
    public sealed class DefaultSeasonSoftResetPolicy : ISeasonSoftResetPolicy
    {
        /// <summary>Singleton instance.</summary>
        public static readonly DefaultSeasonSoftResetPolicy Instance = new DefaultSeasonSoftResetPolicy();

        /// <inheritdoc />
        public RankedStanding ComputeResetStanding(RankedStanding previousStanding, string newSeasonId)
        {
            if (previousStanding == null)
            {
                throw new ArgumentNullException(nameof(previousStanding));
            }

            // Pure integer mean toward DefaultStartingMmr (1200).
            int resetRankedMmr = (previousStanding.RankedMmr + MmrCalculator.DefaultStartingMmr) / 2;

            RankTier resetTier;
            int resetDivision;

            switch (previousStanding.Tier)
            {
                case RankTier.AetherMaster:
                    resetTier = RankTier.Diamond;
                    resetDivision = 3;
                    break;
                case RankTier.Diamond:
                    resetTier = RankTier.Platinum;
                    resetDivision = 3;
                    break;
                case RankTier.Platinum:
                    resetTier = RankTier.Gold;
                    resetDivision = 3;
                    break;
                case RankTier.Gold:
                    resetTier = RankTier.Silver;
                    resetDivision = 3;
                    break;
                case RankTier.Silver:
                    resetTier = RankTier.Bronze;
                    resetDivision = 1;
                    break;
                default:
                    resetTier = RankTier.Bronze;
                    resetDivision = 3;
                    break;
            }

            return new RankedStanding(
                newSeasonId,
                resetTier,
                resetDivision,
                leaguePoints: 0,
                peakTier: resetTier,
                rankedMmr: resetRankedMmr,
                casualMmr: previousStanding.CasualMmr,
                wins: 0,
                losses: 0,
                draws: 0,
                winStreak: 0);
        }
    }

    /// <summary>
    /// Immutable outcome of recording a completed match against a player's <see cref="RankedStanding"/>.
    /// </summary>
    public sealed class StandingUpdateResult
    {
        public RankedStanding PreviousStanding { get; }
        public RankedStanding NewStanding { get; }
        public MatchQueueType QueueType { get; }
        public int LpDelta { get; }
        public int MmrDelta { get; }
        public bool Promoted { get; }
        public bool Demoted { get; }

        public StandingUpdateResult(
            RankedStanding previousStanding,
            RankedStanding newStanding,
            MatchQueueType queueType,
            int lpDelta,
            int mmrDelta,
            bool promoted,
            bool demoted)
        {
            PreviousStanding = previousStanding;
            NewStanding = newStanding;
            QueueType = queueType;
            LpDelta = lpDelta;
            MmrDelta = mmrDelta;
            Promoted = promoted;
            Demoted = demoted;
        }
    }

    /// <summary>
    /// Immutable outcome of transitioning a player from a completed season into a new season.
    /// </summary>
    public sealed class SeasonResetResult
    {
        public string PreviousSeasonId { get; }
        public string NewSeasonId { get; }
        public RankTier AchievedPeakTier { get; }
        public IReadOnlyList<SeasonReward> GrantedRewards { get; }
        public RankedStanding NewSeasonStanding { get; }

        public SeasonResetResult(
            string previousSeasonId,
            string newSeasonId,
            RankTier achievedPeakTier,
            IReadOnlyList<SeasonReward> grantedRewards,
            RankedStanding newSeasonStanding)
        {
            PreviousSeasonId = previousSeasonId;
            NewSeasonId = newSeasonId;
            AchievedPeakTier = achievedPeakTier;
            GrantedRewards = grantedRewards;
            NewSeasonStanding = newSeasonStanding;
        }
    }

    /// <summary>
    /// Pure integer-only progression engine for Practice vs. AI, Unranked Casual (MMR),
    /// and Ranked Ladder (Bronze -&gt; Aether Master) with seasonal soft-reset hooks and rewards.
    /// </summary>
    public sealed class RankedLadderService
    {
        /// <summary>Base LP gained per Ranked win before MMR/streak adjustments.</summary>
        public const int BaseWinLp = 25;

        /// <summary>Base LP lost per Ranked loss before MMR adjustments.</summary>
        public const int BaseLossLp = 20;

        /// <summary>Bonus LP granted on a 3+ win streak below Diamond.</summary>
        public const int WinStreakBonusLp = 10;

        private const int AetherMasterThresholdPoints = 1500; // 5 tiers * 3 divisions * 100 LP

        /// <summary>
        /// Records a completed match result for <paramref name="current"/> according to <paramref name="queueType"/>.
        /// </summary>
        public StandingUpdateResult RecordMatchResult(
            RankedStanding current,
            MatchQueueType queueType,
            PlayerMatchOutcome outcome,
            int opponentMmr)
        {
            if (current == null)
            {
                throw new ArgumentNullException(nameof(current));
            }

            // 1. Practice vs. AI: zero MMR or ladder impact.
            if (queueType == MatchQueueType.PracticeVsAi)
            {
                return new StandingUpdateResult(current, current, queueType, 0, 0, false, false);
            }

            // 2. Unranked Casual: updates Casual MMR only; Ranked standing untouched.
            if (queueType == MatchQueueType.UnrankedCasual)
            {
                int casualDelta = MmrCalculator.CalculateDelta(current.CasualMmr, opponentMmr, outcome);
                int nextCasualMmr = MmrCalculator.ApplyDelta(current.CasualMmr, casualDelta);
                var updatedCasual = new RankedStanding(
                    current.SeasonId,
                    current.Tier,
                    current.Division,
                    current.LeaguePoints,
                    current.PeakTier,
                    current.RankedMmr,
                    nextCasualMmr,
                    current.Wins,
                    current.Losses,
                    current.Draws,
                    current.WinStreak);

                return new StandingUpdateResult(current, updatedCasual, queueType, 0, casualDelta, false, false);
            }

            // 3. Ranked Ladder: updates Ranked MMR + LP/Division/Tier (Bronze -> Aether Master).
            int mmrDelta = MmrCalculator.CalculateDelta(current.RankedMmr, opponentMmr, outcome);
            int nextRankedMmr = MmrCalculator.ApplyDelta(current.RankedMmr, mmrDelta);

            int wins = current.Wins + (outcome == PlayerMatchOutcome.Win ? 1 : 0);
            int losses = current.Losses + (outcome == PlayerMatchOutcome.Loss ? 1 : 0);
            int draws = current.Draws + (outcome == PlayerMatchOutcome.Draw ? 1 : 0);
            int winStreak = outcome == PlayerMatchOutcome.Win ? current.WinStreak + 1 : 0;

            int lpDelta = ComputeRankedLpDelta(current, outcome, opponentMmr, winStreak);
            int currentAbs = current.GetAbsoluteLadderPoints();
            int nextAbs = currentAbs + lpDelta;
            if (nextAbs < 0)
            {
                nextAbs = 0;
            }

            // Actual applied delta after Bronze III 0 LP floor clamp.
            int appliedLpDelta = nextAbs - currentAbs;
            DecomposeAbsolutePoints(nextAbs, out RankTier nextTier, out int nextDivision, out int nextLp);

            RankTier nextPeak = nextTier > current.PeakTier ? nextTier : current.PeakTier;
            bool promoted = nextTier > current.Tier || (nextTier == current.Tier && nextDivision < current.Division);
            bool demoted = nextTier < current.Tier || (nextTier == current.Tier && nextDivision > current.Division);

            var nextStanding = new RankedStanding(
                current.SeasonId,
                nextTier,
                nextDivision,
                nextLp,
                nextPeak,
                nextRankedMmr,
                current.CasualMmr,
                wins,
                losses,
                draws,
                winStreak);

            return new StandingUpdateResult(current, nextStanding, queueType, appliedLpDelta, mmrDelta, promoted, demoted);
        }

        /// <summary>
        /// Grants seasonal rewards based on <paramref name="endingSeasonStanding"/>'s PeakTier and applies
        /// the configured <see cref="ISeasonSoftResetPolicy"/> hook to produce the new season's standing.
        /// </summary>
        public SeasonResetResult ApplySeasonSoftReset(
            RankedStanding endingSeasonStanding,
            SeasonDefinition endingSeason,
            SeasonDefinition nextSeason,
            ISeasonSoftResetPolicy resetPolicy = null)
        {
            if (endingSeasonStanding == null)
            {
                throw new ArgumentNullException(nameof(endingSeasonStanding));
            }

            if (endingSeason == null)
            {
                throw new ArgumentNullException(nameof(endingSeason));
            }

            if (nextSeason == null)
            {
                throw new ArgumentNullException(nameof(nextSeason));
            }

            ISeasonSoftResetPolicy policy = resetPolicy ?? DefaultSeasonSoftResetPolicy.Instance;
            IReadOnlyList<SeasonReward> rewards = endingSeason.GetUnlockedRewards(endingSeasonStanding.PeakTier);
            RankedStanding resetStanding = policy.ComputeResetStanding(endingSeasonStanding, nextSeason.SeasonId);

            return new SeasonResetResult(
                endingSeason.SeasonId,
                nextSeason.SeasonId,
                endingSeasonStanding.PeakTier,
                rewards,
                resetStanding);
        }

        private static int ComputeRankedLpDelta(
            RankedStanding current,
            PlayerMatchOutcome outcome,
            int opponentMmr,
            int newWinStreak)
        {
            if (outcome == PlayerMatchOutcome.Draw)
            {
                return 0;
            }

            // Integer MMR difficulty modifier clamped to [-6, +6].
            int mmrMod = (opponentMmr - current.RankedMmr) / 50;
            if (mmrMod > 6)
            {
                mmrMod = 6;
            }
            else if (mmrMod < -6)
            {
                mmrMod = -6;
            }

            if (outcome == PlayerMatchOutcome.Win)
            {
                int streakBonus = (current.Tier < RankTier.Diamond && newWinStreak >= 3) ? WinStreakBonusLp : 0;
                int gain = BaseWinLp + mmrMod + streakBonus;
                return gain < 10 ? 10 : gain;
            }

            // Loss: Bronze players lose reduced LP; floor at -10 minimum loss.
            int baseLoss = current.Tier == RankTier.Bronze ? 12 : BaseLossLp;
            int loss = baseLoss - mmrMod;
            if (loss < 10)
            {
                loss = 10;
            }

            return -loss;
        }

        private static void DecomposeAbsolutePoints(
            int absolutePoints,
            out RankTier tier,
            out int division,
            out int lp)
        {
            if (absolutePoints >= AetherMasterThresholdPoints)
            {
                tier = RankTier.AetherMaster;
                division = 0;
                lp = absolutePoints - AetherMasterThresholdPoints;
                return;
            }

            int tierIndex = absolutePoints / 300;
            int rem = absolutePoints % 300;
            int divFromBottom = rem / 100; // 0 -> III, 1 -> II, 2 -> I
            tier = (RankTier)tierIndex;
            division = 3 - divFromBottom;
            lp = rem % 100;
        }
    }
}
