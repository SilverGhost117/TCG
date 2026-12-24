using System;
using System.Collections.Generic;
using System.Globalization;
using Aethercrown.Core.Rules;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Net
{
    /// <summary>
    /// Immutable delta record pairing an accepted <see cref="MatchCommandEnvelope"/> with its authoritative result.
    /// </summary>
    public sealed class MatchDeltaEntry
    {
        /// <summary>Gets the 1-based sequence number of this delta.</summary>
        public int Seq => Envelope.Seq;

        /// <summary>Gets the accepted command envelope.</summary>
        public MatchCommandEnvelope Envelope { get; }

        /// <summary>Gets the authoritative accepted result.</summary>
        public MatchCommandResult Result { get; }

        /// <summary>
        /// Initializes a new <see cref="MatchDeltaEntry"/>.
        /// </summary>
        public MatchDeltaEntry(MatchCommandEnvelope envelope, MatchCommandResult result)
        {
            Envelope = envelope ?? throw new ArgumentNullException(nameof(envelope));
            Result = result ?? throw new ArgumentNullException(nameof(result));
        }
    }

    /// <summary>
    /// Immutable authoritative checkpoint built via <see cref="GameState.DeepClone()"/>.
    /// Always hands out fresh deep clones so the stored checkpoint cannot be mutated by consumers.
    /// </summary>
    public sealed class MatchSnapshot
    {
        private readonly GameState _frozenState;

        /// <summary>Gets the match identifier.</summary>
        public string MatchId { get; }

        /// <summary>Gets the sequence number at which this snapshot was captured.</summary>
        public int SnapshotSeq { get; }

        /// <summary>Gets the deterministic 64-bit hash of the frozen state.</summary>
        public ulong SnapshotStateHash { get; }

        /// <summary>
        /// Initializes a new <see cref="MatchSnapshot"/> by deep-cloning <paramref name="state"/>.
        /// </summary>
        public MatchSnapshot(string matchId, int snapshotSeq, GameState state)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                throw new ArgumentException("MatchId cannot be null or whitespace.", nameof(matchId));
            }

            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            MatchId = matchId.Trim();
            SnapshotSeq = snapshotSeq;
            _frozenState = state.DeepClone();
            SnapshotStateHash = GameStateHasher.ComputeHash(_frozenState);
        }

        /// <summary>
        /// Returns an independent <see cref="GameState.DeepClone()"/> copy of this snapshot.
        /// </summary>
        public GameState CreateStateCopy()
        {
            return _frozenState.DeepClone();
        }
    }

    /// <summary>
    /// Authoritative snapshot + delta resync payload used to recover desynced or reconnecting peers.
    /// Replays delta commands deterministically atop a <see cref="GameState.DeepClone()"/> checkpoint.
    /// </summary>
    public sealed class MatchResyncPackage
    {
        private readonly MatchDeltaEntry[] _deltaLog;

        /// <summary>Gets the match identifier.</summary>
        public string MatchId { get; }

        /// <summary>Gets the base checkpoint snapshot captured via <see cref="GameState.DeepClone()"/>.</summary>
        public MatchSnapshot BaseSnapshot { get; }

        /// <summary>Gets the ordered accepted deltas strictly following <see cref="BaseSnapshot"/>.</summary>
        public IReadOnlyList<MatchDeltaEntry> DeltaLog { get; }

        /// <summary>Gets the authoritative sequence number after applying all deltas.</summary>
        public int CurrentSeq { get; }

        /// <summary>Gets the authoritative state hash after applying all deltas.</summary>
        public ulong CurrentStateHash { get; }

        /// <summary>
        /// Initializes a new <see cref="MatchResyncPackage"/>.
        /// </summary>
        public MatchResyncPackage(
            string matchId,
            MatchSnapshot baseSnapshot,
            IReadOnlyList<MatchDeltaEntry> deltaLog,
            int currentSeq,
            ulong currentStateHash)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                throw new ArgumentException("MatchId cannot be null or whitespace.", nameof(matchId));
            }

            MatchId = matchId.Trim();
            BaseSnapshot = baseSnapshot ?? throw new ArgumentNullException(nameof(baseSnapshot));
            CurrentSeq = currentSeq;
            CurrentStateHash = currentStateHash;

            if (deltaLog == null || deltaLog.Count == 0)
            {
                _deltaLog = Array.Empty<MatchDeltaEntry>();
            }
            else
            {
                _deltaLog = new MatchDeltaEntry[deltaLog.Count];
                for (int i = 0; i < deltaLog.Count; i++)
                {
                    _deltaLog[i] = deltaLog[i];
                }
            }

            DeltaLog = Array.AsReadOnly(_deltaLog);
        }

        /// <summary>
        /// Reconstructs the authoritative <see cref="GameState"/> by deep-cloning <see cref="BaseSnapshot"/>
        /// and replaying every delta in <see cref="DeltaLog"/> through <paramref name="machine"/>.
        /// Verifies the reconstructed state hash matches <see cref="CurrentStateHash"/>.
        /// </summary>
        public GameState ReconstructState(TurnPhaseMachine machine, out List<GameEvent> replayedEvents)
        {
            if (machine == null)
            {
                throw new ArgumentNullException(nameof(machine));
            }

            GameState reconstructed = BaseSnapshot.CreateStateCopy();
            replayedEvents = new List<GameEvent>(_deltaLog.Length * 4);

            for (int i = 0; i < _deltaLog.Length; i++)
            {
                MatchDeltaEntry delta = _deltaLog[i];
                List<GameEvent> stepEvents = machine.ExecuteAction(reconstructed, delta.Envelope.PlayerAction);
                for (int e = 0; e < stepEvents.Count; e++)
                {
                    replayedEvents.Add(stepEvents[e]);
                }

                ulong stepHash = GameStateHasher.ComputeHash(reconstructed);
                if (stepHash != delta.Result.ResultingStateHash)
                {
                    throw new InvalidOperationException(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Resync delta replay diverged at Seq {0}: expected hash {1:X16}, computed {2:X16}.",
                            delta.Seq,
                            delta.Result.ResultingStateHash,
                            stepHash));
                }
            }

            ulong finalHash = GameStateHasher.ComputeHash(reconstructed);
            if (finalHash != CurrentStateHash)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Resync final state hash mismatch: expected {0:X16}, computed {1:X16}.",
                        CurrentStateHash,
                        finalHash));
            }

            return reconstructed;
        }
    }
}
