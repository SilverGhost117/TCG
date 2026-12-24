using System;
using Aethercrown.Core.Deck;

namespace Aethercrown.Core.Competitive
{
    /// <summary>
    /// Supported match queues for Sprint 3.
    /// </summary>
    public enum MatchQueueType
    {
        /// <summary>Offline or solo practice match against deterministic AI; zero MMR or ladder impact.</summary>
        PracticeVsAi = 0,

        /// <summary>Unranked 1v1 PvP using hidden integer Casual MMR; does not alter Ranked Tier/LP.</summary>
        UnrankedCasual = 1,

        /// <summary>Competitive 1v1 PvP advancing seasonal Ranked Ladder (Bronze -&gt; Aether Master) and Ranked MMR.</summary>
        RankedLadder = 2
    }

    /// <summary>
    /// Perspective outcome of a completed match for a single player.
    /// </summary>
    public enum PlayerMatchOutcome
    {
        Loss = 0,
        Draw = 1,
        Win = 2
    }

    /// <summary>
    /// Immutable rules configuration for a match queue.
    /// </summary>
    public sealed class MatchQueueDefinition
    {
        /// <summary>Gets the queue category.</summary>
        public MatchQueueType QueueType { get; }

        /// <summary>Gets the active SeasonId (e.g. "2026-S1").</summary>
        public string SeasonId { get; }

        /// <summary>Gets whether decks entering this queue must satisfy <see cref="RequiredSetAllowlist"/>.</summary>
        public bool EnforcesSetRotation { get; }

        /// <summary>Gets whether match outcomes adjust Casual MMR.</summary>
        public bool AffectsCasualMmr { get; }

        /// <summary>Gets whether match outcomes adjust Ranked Tier, LP, and Ranked MMR.</summary>
        public bool AffectsRankedLadder { get; }

        /// <summary>Gets the per-turn clock duration in milliseconds (0 = untimed).</summary>
        public int TurnDurationMs { get; }

        /// <summary>Gets the per-action inactivity timeout in milliseconds (0 = untimed).</summary>
        public int ActionTimeoutMs { get; }

        /// <summary>Gets the disconnect/reconnect grace window in milliseconds (0 = immediate forfeit / offline).</summary>
        public int DisconnectGraceMs { get; }

        /// <summary>Gets the optional set-rotation allowlist enforced during deck submission.</summary>
        public CardSetAllowlist RequiredSetAllowlist { get; }

        /// <summary>
        /// Initializes a new <see cref="MatchQueueDefinition"/>.
        /// </summary>
        public MatchQueueDefinition(
            MatchQueueType queueType,
            string seasonId,
            bool enforcesSetRotation,
            bool affectsCasualMmr,
            bool affectsRankedLadder,
            int turnDurationMs,
            int actionTimeoutMs,
            int disconnectGraceMs,
            CardSetAllowlist requiredSetAllowlist)
        {
            if (string.IsNullOrWhiteSpace(seasonId))
            {
                throw new ArgumentException("SeasonId cannot be null or whitespace.", nameof(seasonId));
            }

            QueueType = queueType;
            SeasonId = seasonId.Trim();
            EnforcesSetRotation = enforcesSetRotation;
            AffectsCasualMmr = affectsCasualMmr;
            AffectsRankedLadder = affectsRankedLadder;
            TurnDurationMs = turnDurationMs < 0 ? 0 : turnDurationMs;
            ActionTimeoutMs = actionTimeoutMs < 0 ? 0 : actionTimeoutMs;
            DisconnectGraceMs = disconnectGraceMs < 0 ? 0 : disconnectGraceMs;
            RequiredSetAllowlist = requiredSetAllowlist;
        }

        /// <summary>Creates the standard Practice vs. AI queue definition.</summary>
        public static MatchQueueDefinition CreatePracticeVsAi(string seasonId, CardSetAllowlist allowlist = null)
        {
            return new MatchQueueDefinition(
                MatchQueueType.PracticeVsAi,
                seasonId,
                enforcesSetRotation: false,
                affectsCasualMmr: false,
                affectsRankedLadder: false,
                turnDurationMs: 0,
                actionTimeoutMs: 0,
                disconnectGraceMs: 0,
                requiredSetAllowlist: allowlist ?? CardSetAllowlist.CreateUnlimited(seasonId));
        }

        /// <summary>Creates the standard Unranked Casual (MMR) 1v1 PvP queue definition.</summary>
        public static MatchQueueDefinition CreateUnrankedCasual(string seasonId, CardSetAllowlist allowlist = null)
        {
            return new MatchQueueDefinition(
                MatchQueueType.UnrankedCasual,
                seasonId,
                enforcesSetRotation: allowlist != null && !allowlist.AllowAllWhenEmpty,
                affectsCasualMmr: true,
                affectsRankedLadder: false,
                turnDurationMs: 90000,
                actionTimeoutMs: 45000,
                disconnectGraceMs: 60000,
                requiredSetAllowlist: allowlist ?? CardSetAllowlist.CreateUnlimited(seasonId));
        }

        /// <summary>Creates the standard Ranked Ladder 1v1 PvP queue definition.</summary>
        public static MatchQueueDefinition CreateRankedLadder(string seasonId, CardSetAllowlist standardAllowlist)
        {
            if (standardAllowlist == null)
            {
                throw new ArgumentNullException(nameof(standardAllowlist));
            }

            return new MatchQueueDefinition(
                MatchQueueType.RankedLadder,
                seasonId,
                enforcesSetRotation: true,
                affectsCasualMmr: false,
                affectsRankedLadder: true,
                turnDurationMs: 75000,
                actionTimeoutMs: 30000,
                disconnectGraceMs: 60000,
                requiredSetAllowlist: standardAllowlist);
        }
    }
}
