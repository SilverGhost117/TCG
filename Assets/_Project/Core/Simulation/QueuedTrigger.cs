using System;

namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Immutable pending trigger entry stored inside <see cref="GameState"/> so mid-stack
    /// <see cref="GameState.DeepClone()"/> preserves exact FIFO queue parity.
    /// </summary>
    public sealed class QueuedTrigger
    {
        /// <summary>Gets the runtime InstanceId of the card emitting this trigger.</summary>
        public int SourceInstanceId { get; }

        /// <summary>Gets the immutable CardId of the source card.</summary>
        public string SourceCardId { get; }

        /// <summary>Gets the player index (0 or 1) who owns the trigger.</summary>
        public int OwnerPlayerId { get; }

        /// <summary>Gets whether the source card was Evolved when this trigger was queued.</summary>
        public bool SourceWasEvolved { get; }

        /// <summary>Gets the exact DSL clause string to execute (e.g., "OnEvolve:DamageUnit(3)").</summary>
        public string RawClauseScript { get; }

        /// <summary>Gets the requested primary target InstanceId (-1 if none).</summary>
        public int PrimaryTargetInstanceId { get; }

        /// <summary>Gets the requested secondary target InstanceId (-1 if none).</summary>
        public int SecondaryTargetInstanceId { get; }

        /// <summary>Gets the requested discard card InstanceId (-1 if none).</summary>
        public int DiscardCardInstanceId { get; }

        /// <summary>Gets the count of other cards played earlier this turn (for IfFlourish evaluation).</summary>
        public int PriorCardsPlayedThisTurn { get; }

        /// <summary>Gets the 0-based order index of this clause within its parent trigger batch (used to route primary vs secondary targets).</summary>
        public int ClauseOrderInBatch { get; }

        /// <summary>
        /// Gets whether optional Soulcraft (<c>SpendSoul(X)</c>) gates are accepted for this trigger execution context.
        /// Defaults to <c>true</c> for backwards compatibility.
        /// </summary>
        public bool SpendSoulChoice { get; }

        /// <summary>
        /// Initializes a new immutable <see cref="QueuedTrigger"/>.
        /// </summary>
        public QueuedTrigger(
            int sourceInstanceId,
            string sourceCardId,
            int ownerPlayerId,
            bool sourceWasEvolved,
            string rawClauseScript,
            int primaryTargetInstanceId,
            int secondaryTargetInstanceId,
            int discardCardInstanceId,
            int priorCardsPlayedThisTurn,
            int clauseOrderInBatch,
            bool spendSoulChoice = true)
        {
            SourceInstanceId = sourceInstanceId;
            SourceCardId = sourceCardId ?? string.Empty;
            OwnerPlayerId = ownerPlayerId;
            SourceWasEvolved = sourceWasEvolved;
            RawClauseScript = rawClauseScript ?? throw new ArgumentNullException(nameof(rawClauseScript));
            PrimaryTargetInstanceId = primaryTargetInstanceId;
            SecondaryTargetInstanceId = secondaryTargetInstanceId;
            DiscardCardInstanceId = discardCardInstanceId;
            PriorCardsPlayedThisTurn = priorCardsPlayedThisTurn;
            ClauseOrderInBatch = clauseOrderInBatch;
            SpendSoulChoice = spendSoulChoice;
        }
    }
}
