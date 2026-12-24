using System;
using System.Collections.Generic;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Net
{
    /// <summary>
    /// Peer-side deterministic replica that tracks local <see cref="GameState"/>, verifies authoritative
    /// hashes/events on every accepted command, and recovers cleanly from desyncs via <see cref="MatchResyncPackage"/>.
    /// </summary>
    public sealed class MatchReplicaClient
    {
        private readonly TurnPhaseMachine _machine;
        private readonly List<GameEvent> _committedEventHistory;
        private GameState _localState;

        /// <summary>Gets the match identifier.</summary>
        public string MatchId { get; }

        /// <summary>Gets this peer's seat slot (0 or 1).</summary>
        public int LocalPlayerSlot { get; }

        /// <summary>Gets the latest applied authoritative sequence number.</summary>
        public int LastAppliedSeq { get; private set; }

        /// <summary>Gets the deterministic 64-bit hash of the local replica state.</summary>
        public ulong LocalStateHash { get; private set; }

        /// <summary>Gets whether this replica detected a sequence gap or state hash mismatch and requires resync.</summary>
        public bool NeedsResync { get; private set; }

        /// <summary>Gets the read-only local replica state.</summary>
        public GameState LocalState => _localState;

        /// <summary>Gets all committed <see cref="GameEvent"/>s observed by this peer in exact playback order.</summary>
        public IReadOnlyList<GameEvent> CommittedEventHistory => _committedEventHistory;

        /// <summary>
        /// Initializes a new <see cref="MatchReplicaClient"/> from a cloned initial <see cref="GameState"/>.
        /// </summary>
        public MatchReplicaClient(
            string matchId,
            int localPlayerSlot,
            GameState initialState,
            TurnPhaseMachine machine = null)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                throw new ArgumentException("MatchId cannot be null or whitespace.", nameof(matchId));
            }

            if (localPlayerSlot != 0 && localPlayerSlot != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(localPlayerSlot), "LocalPlayerSlot must be 0 or 1.");
            }

            if (initialState == null)
            {
                throw new ArgumentNullException(nameof(initialState));
            }

            MatchId = matchId.Trim();
            LocalPlayerSlot = localPlayerSlot;
            _machine = machine ?? new TurnPhaseMachine();
            _localState = initialState.DeepClone();
            LastAppliedSeq = 0;
            LocalStateHash = GameStateHasher.ComputeHash(_localState);
            NeedsResync = false;
            _committedEventHistory = new List<GameEvent>(64);
        }

        /// <summary>
        /// Builds a signed <see cref="MatchCommandEnvelope"/> for submission to the host.
        /// </summary>
        public MatchCommandEnvelope CreateEnvelope(PlayerAction action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            return new MatchCommandEnvelope(
                MatchId,
                LastAppliedSeq + 1,
                LocalPlayerSlot,
                action,
                LocalStateHash);
        }

        /// <summary>
        /// Applies an authoritative <see cref="MatchCommandResult"/> broadcast by the host.
        /// Returns true if applied cleanly in lockstep; sets <paramref name="desyncDetected"/> true if resync is required.
        /// </summary>
        public bool ApplyAuthoritativeResult(
            MatchCommandEnvelope envelope,
            MatchCommandResult result,
            out List<GameEvent> localEvents,
            out bool desyncDetected)
        {
            localEvents = new List<GameEvent>(0);
            desyncDetected = false;

            if (envelope == null || result == null)
            {
                return false;
            }

            if (!string.Equals(result.MatchId, MatchId, StringComparison.Ordinal))
            {
                return false;
            }

            if (!result.IsAccepted)
            {
                if (result.RequiresResync && envelope.PlayerSlot == LocalPlayerSlot)
                {
                    NeedsResync = true;
                    desyncDetected = true;
                }

                return false;
            }

            if (result.Seq != LastAppliedSeq + 1)
            {
                NeedsResync = true;
                desyncDetected = true;
                return false;
            }

            ActionValidationResult localValidation = _machine.ValidateAction(_localState, envelope.PlayerAction);
            if (!localValidation.IsValid)
            {
                NeedsResync = true;
                desyncDetected = true;
                return false;
            }

            localEvents = _machine.ExecuteAction(_localState, envelope.PlayerAction);
            ulong computedHash = GameStateHasher.ComputeHash(_localState);

            if (computedHash != result.ResultingStateHash
                || !AreEventTypesIdentical(localEvents, result.AppliedEvents))
            {
                NeedsResync = true;
                desyncDetected = true;
                return false;
            }

            LastAppliedSeq = result.Seq;
            LocalStateHash = computedHash;
            NeedsResync = false;

            for (int i = 0; i < localEvents.Count; i++)
            {
                _committedEventHistory.Add(localEvents[i]);
            }

            return true;
        }

        /// <summary>
        /// Recovers this replica from a desync or disconnect using an authoritative snapshot + delta package.
        /// </summary>
        public void ApplyResyncPackage(MatchResyncPackage package, out List<GameEvent> replayedEvents)
        {
            if (package == null)
            {
                throw new ArgumentNullException(nameof(package));
            }

            if (!string.Equals(package.MatchId, MatchId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Resync package MatchId does not match this replica.");
            }

            GameState recovered = package.ReconstructState(_machine, out replayedEvents);
            _localState = recovered;
            LastAppliedSeq = package.CurrentSeq;
            LocalStateHash = package.CurrentStateHash;
            NeedsResync = false;
        }

        private static bool AreEventTypesIdentical(
            IReadOnlyList<GameEvent> localEvents,
            IReadOnlyList<GameEvent> authoritativeEvents)
        {
            if (localEvents.Count != authoritativeEvents.Count)
            {
                return false;
            }

            for (int i = 0; i < localEvents.Count; i++)
            {
                if (localEvents[i].EventType != authoritativeEvents[i].EventType)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
