using System;
using System.Collections.Generic;
using System.Globalization;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Net
{
    /// <summary>
    /// Authoritative match authority wrapping <see cref="TurnPhaseMachine.ValidateAction"/> and
    /// <see cref="TurnPhaseMachine.ExecuteAction"/> with sequence checks, deterministic hash verification,
    /// and snapshot + delta resync via <see cref="GameState.DeepClone()"/>.
    /// </summary>
    public sealed class AuthoritativeMatchHost
    {
        private readonly TurnPhaseMachine _machine;
        private readonly GameState _authoritativeState;
        private readonly List<MatchDeltaEntry> _deltaLog;
        private readonly int _autoCheckpointInterval;
        private MatchSnapshot _checkpointSnapshot;

        /// <summary>Gets the unique identifier for this authoritative match.</summary>
        public string MatchId { get; }

        /// <summary>Gets the latest accepted 1-based sequence number (0 before any command).</summary>
        public int CurrentSeq { get; private set; }

        /// <summary>Gets the current deterministic 64-bit hash of the authoritative state.</summary>
        public ulong CurrentStateHash { get; private set; }

        /// <summary>Gets the current match outcome.</summary>
        public MatchResult MatchResult => _authoritativeState.MatchResult;

        /// <summary>Gets the active player seat index (0 or 1).</summary>
        public int ActivePlayerIndex => _authoritativeState.ActivePlayerIndex;

        /// <summary>Gets the current turn phase.</summary>
        public TurnPhase CurrentPhase => _authoritativeState.CurrentPhase;

        /// <summary>Gets the sequence number of the latest stored checkpoint snapshot.</summary>
        public int CheckpointSeq => _checkpointSnapshot.SnapshotSeq;

        /// <summary>Gets the number of delta entries recorded since the latest checkpoint.</summary>
        public int DeltaCountSinceCheckpoint => _deltaLog.Count;

        /// <summary>
        /// Initializes a new <see cref="AuthoritativeMatchHost"/> from an initial <see cref="GameState"/>.
        /// Clones <paramref name="initialState"/> internally so external mutations cannot corrupt authority state.
        /// </summary>
        public AuthoritativeMatchHost(
            string matchId,
            GameState initialState,
            TurnPhaseMachine machine = null,
            int autoCheckpointInterval = 16)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                throw new ArgumentException("MatchId cannot be null or whitespace.", nameof(matchId));
            }

            if (initialState == null)
            {
                throw new ArgumentNullException(nameof(initialState));
            }

            if (autoCheckpointInterval < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(autoCheckpointInterval), "Auto-checkpoint interval cannot be negative.");
            }

            MatchId = matchId.Trim();
            _machine = machine ?? new TurnPhaseMachine();
            _authoritativeState = initialState.DeepClone();
            _autoCheckpointInterval = autoCheckpointInterval;
            CurrentSeq = 0;
            CurrentStateHash = GameStateHasher.ComputeHash(_authoritativeState);
            _checkpointSnapshot = new MatchSnapshot(MatchId, 0, _authoritativeState);
            _deltaLog = new List<MatchDeltaEntry>(32);
        }

        /// <summary>
        /// Returns an independent <see cref="GameState.DeepClone()"/> copy of the current authoritative state.
        /// </summary>
        public GameState GetStateSnapshotCopy()
        {
            return _authoritativeState.DeepClone();
        }

        /// <summary>
        /// Validates and executes a submitted <see cref="MatchCommandEnvelope"/> against authoritative state.
        /// Rejections never mutate <see cref="GameState"/> or advance <see cref="CurrentSeq"/>.
        /// </summary>
        public MatchCommandResult SubmitCommand(MatchCommandEnvelope envelope)
        {
            if (envelope == null)
            {
                return MatchCommandResult.Rejected(
                    MatchId,
                    CurrentSeq,
                    MatchCommandRejectionReason.InvalidEnvelope,
                    "Command envelope cannot be null.",
                    CurrentStateHash);
            }

            if (!string.Equals(envelope.MatchId, MatchId, StringComparison.Ordinal))
            {
                return MatchCommandResult.Rejected(
                    MatchId,
                    envelope.Seq,
                    MatchCommandRejectionReason.MatchIdMismatch,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Envelope MatchId '{0}' does not match host MatchId '{1}'.",
                        envelope.MatchId,
                        MatchId),
                    CurrentStateHash);
            }

            int expectedSeq = CurrentSeq + 1;
            if (envelope.Seq != expectedSeq)
            {
                return MatchCommandResult.Rejected(
                    MatchId,
                    envelope.Seq,
                    MatchCommandRejectionReason.InvalidSequenceNumber,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Expected sequence {0}, but received {1}.",
                        expectedSeq,
                        envelope.Seq),
                    CurrentStateHash);
            }

            if ((envelope.PlayerSlot != 0 && envelope.PlayerSlot != 1)
                || envelope.PlayerSlot != envelope.PlayerAction.PlayerId)
            {
                return MatchCommandResult.Rejected(
                    MatchId,
                    envelope.Seq,
                    MatchCommandRejectionReason.PlayerSlotMismatch,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Envelope PlayerSlot ({0}) does not match PlayerAction.PlayerId ({1}).",
                        envelope.PlayerSlot,
                        envelope.PlayerAction.PlayerId),
                    CurrentStateHash);
            }

            if (envelope.ExpectedStateHash != MatchCommandEnvelope.AnyStateHash
                && envelope.ExpectedStateHash != CurrentStateHash)
            {
                return MatchCommandResult.Rejected(
                    MatchId,
                    envelope.Seq,
                    MatchCommandRejectionReason.StateHashMismatch,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "State hash mismatch: client expected {0:X16}, authority is {1:X16}.",
                        envelope.ExpectedStateHash,
                        CurrentStateHash),
                    CurrentStateHash);
            }

            ActionValidationResult validation = _machine.ValidateAction(_authoritativeState, envelope.PlayerAction);
            if (!validation.IsValid)
            {
                return MatchCommandResult.Rejected(
                    MatchId,
                    envelope.Seq,
                    MatchCommandRejectionReason.IllegalAction,
                    validation.Reason,
                    CurrentStateHash,
                    validation.ErrorCode);
            }

            List<GameEvent> appliedEvents = _machine.ExecuteAction(_authoritativeState, envelope.PlayerAction);
            CurrentSeq = expectedSeq;
            CurrentStateHash = GameStateHasher.ComputeHash(_authoritativeState);

            MatchCommandResult accepted = MatchCommandResult.Accepted(MatchId, CurrentSeq, appliedEvents, CurrentStateHash);
            _deltaLog.Add(new MatchDeltaEntry(envelope, accepted));

            if (_autoCheckpointInterval > 0 && _deltaLog.Count >= _autoCheckpointInterval)
            {
                CaptureSnapshotCheckpoint();
            }

            return accepted;
        }

        /// <summary>
        /// Submits an authoritative timeout EndTurn for the active player (e.g., turn/action timer expired).
        /// </summary>
        public MatchCommandResult ForceTimeoutEndTurn(out MatchCommandEnvelope generatedEnvelope)
        {
            int activeSlot = _authoritativeState.ActivePlayerIndex;
            generatedEnvelope = new MatchCommandEnvelope(
                MatchId,
                CurrentSeq + 1,
                activeSlot,
                PlayerAction.EndTurn(activeSlot),
                CurrentStateHash);
            return SubmitCommand(generatedEnvelope);
        }

        /// <summary>
        /// Submits an authoritative forfeit/concede for <paramref name="forfeitingPlayerSlot"/>
        /// (e.g., disconnect grace expiry or explicit forfeit) producing a terminal <see cref="MatchResult"/>.
        /// </summary>
        public MatchCommandResult ForceForfeit(int forfeitingPlayerSlot, out MatchCommandEnvelope generatedEnvelope)
        {
            generatedEnvelope = new MatchCommandEnvelope(
                MatchId,
                CurrentSeq + 1,
                forfeitingPlayerSlot,
                PlayerAction.Concede(forfeitingPlayerSlot),
                CurrentStateHash);
            return SubmitCommand(generatedEnvelope);
        }

        /// <summary>
        /// Captures a fresh <see cref="GameState.DeepClone()"/> checkpoint at <see cref="CurrentSeq"/>
        /// and compacts the delta log.
        /// </summary>
        public void CaptureSnapshotCheckpoint()
        {
            _checkpointSnapshot = new MatchSnapshot(MatchId, CurrentSeq, _authoritativeState);
            _deltaLog.Clear();
        }

        /// <summary>
        /// Builds a snapshot + delta <see cref="MatchResyncPackage"/> from the latest checkpoint
        /// plus all subsequent accepted deltas up to <see cref="CurrentSeq"/>.
        /// </summary>
        public MatchResyncPackage BuildResyncPackage()
        {
            return new MatchResyncPackage(
                MatchId,
                _checkpointSnapshot,
                _deltaLog,
                CurrentSeq,
                CurrentStateHash);
        }
    }
}
