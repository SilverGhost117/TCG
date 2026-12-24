using System;
using System.Collections.Generic;
using System.Globalization;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Net
{
    /// <summary>
    /// High-level disposition of an authoritative <see cref="MatchCommandEnvelope"/>.
    /// </summary>
    public enum MatchCommandStatus
    {
        /// <summary>Envelope passed validation, executed against GameState, and advanced Seq.</summary>
        Accepted = 0,

        /// <summary>Envelope failed envelope, hash, or gameplay validation; GameState was not mutated.</summary>
        Rejected = 1
    }

    /// <summary>
    /// Typed reason explaining why a <see cref="MatchCommandEnvelope"/> was rejected by the host.
    /// </summary>
    public enum MatchCommandRejectionReason
    {
        /// <summary>Command was accepted.</summary>
        None = 0,

        /// <summary>Envelope was null or malformed.</summary>
        InvalidEnvelope = 1,

        /// <summary>Envelope MatchId did not match this authoritative match.</summary>
        MatchIdMismatch = 2,

        /// <summary>Envelope Seq was out of order or duplicated.</summary>
        InvalidSequenceNumber = 3,

        /// <summary>Envelope PlayerSlot did not match PlayerAction.PlayerId or was not 0/1.</summary>
        PlayerSlotMismatch = 4,

        /// <summary>Envelope ExpectedStateHash diverged from the authoritative GameState hash.</summary>
        StateHashMismatch = 5,

        /// <summary>TurnPhaseMachine.ValidateAction rejected the PlayerAction.</summary>
        IllegalAction = 6
    }

    /// <summary>
    /// Immutable authoritative response returned by <see cref="AuthoritativeMatchHost"/> for each submitted command.
    /// </summary>
    public sealed class MatchCommandResult
    {
        private readonly GameEvent[] _appliedEvents;

        /// <summary>Gets the match identifier.</summary>
        public string MatchId { get; }

        /// <summary>Gets the sequence number associated with this result.</summary>
        public int Seq { get; }

        /// <summary>Gets whether the command was Accepted or Rejected.</summary>
        public MatchCommandStatus Status { get; }

        /// <summary>Gets true when <see cref="Status"/> is <see cref="MatchCommandStatus.Accepted"/>.</summary>
        public bool IsAccepted => Status == MatchCommandStatus.Accepted;

        /// <summary>Gets the typed rejection reason (None when accepted).</summary>
        public MatchCommandRejectionReason RejectionReason { get; }

        /// <summary>Gets the underlying <see cref="ActionValidationErrorCode"/> when rejected as an illegal gameplay action.</summary>
        public ActionValidationErrorCode ActionErrorCode { get; }

        /// <summary>Gets the human-readable diagnostic reason (empty when accepted).</summary>
        public string Reason { get; }

        /// <summary>Gets the ordered read-only list of <see cref="GameEvent"/>s emitted when accepted (empty when rejected).</summary>
        public IReadOnlyList<GameEvent> AppliedEvents { get; }

        /// <summary>Gets the authoritative 64-bit state hash after processing this command.</summary>
        public ulong ResultingStateHash { get; }

        /// <summary>Gets whether the sender should be sent a snapshot+delta resync package.</summary>
        public bool RequiresResync =>
            RejectionReason == MatchCommandRejectionReason.StateHashMismatch
            || RejectionReason == MatchCommandRejectionReason.InvalidSequenceNumber;

        private MatchCommandResult(
            string matchId,
            int seq,
            MatchCommandStatus status,
            MatchCommandRejectionReason rejectionReason,
            ActionValidationErrorCode actionErrorCode,
            string reason,
            GameEvent[] appliedEvents,
            ulong resultingStateHash)
        {
            MatchId = matchId ?? string.Empty;
            Seq = seq;
            Status = status;
            RejectionReason = rejectionReason;
            ActionErrorCode = actionErrorCode;
            Reason = reason ?? string.Empty;
            _appliedEvents = appliedEvents ?? Array.Empty<GameEvent>();
            AppliedEvents = Array.AsReadOnly(_appliedEvents);
            ResultingStateHash = resultingStateHash;
        }

        /// <summary>Creates an <see cref="MatchCommandStatus.Accepted"/> result.</summary>
        public static MatchCommandResult Accepted(
            string matchId,
            int seq,
            IReadOnlyList<GameEvent> appliedEvents,
            ulong resultingStateHash)
        {
            GameEvent[] copy;
            if (appliedEvents == null || appliedEvents.Count == 0)
            {
                copy = Array.Empty<GameEvent>();
            }
            else
            {
                copy = new GameEvent[appliedEvents.Count];
                for (int i = 0; i < appliedEvents.Count; i++)
                {
                    copy[i] = appliedEvents[i];
                }
            }

            return new MatchCommandResult(
                matchId,
                seq,
                MatchCommandStatus.Accepted,
                MatchCommandRejectionReason.None,
                ActionValidationErrorCode.None,
                string.Empty,
                copy,
                resultingStateHash);
        }

        /// <summary>Creates a <see cref="MatchCommandStatus.Rejected"/> result.</summary>
        public static MatchCommandResult Rejected(
            string matchId,
            int seq,
            MatchCommandRejectionReason rejectionReason,
            string reason,
            ulong currentAuthoritativeHash,
            ActionValidationErrorCode actionErrorCode = ActionValidationErrorCode.None)
        {
            return new MatchCommandResult(
                matchId,
                seq,
                MatchCommandStatus.Rejected,
                rejectionReason,
                actionErrorCode,
                reason,
                Array.Empty<GameEvent>(),
                currentAuthoritativeHash);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return IsAccepted
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "Accepted [Match={0}, Seq={1}, Events={2}, Hash={3:X16}]",
                    MatchId,
                    Seq,
                    _appliedEvents.Length,
                    ResultingStateHash)
                : string.Format(
                    CultureInfo.InvariantCulture,
                    "Rejected [Match={0}, Seq={1}, Reason={2}/{3}: {4}, AuthHash={5:X16}]",
                    MatchId,
                    Seq,
                    RejectionReason,
                    ActionErrorCode,
                    Reason,
                    ResultingStateHash);
        }
    }
}
