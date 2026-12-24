using System;
using System.Collections.Generic;
using Aethercrown.Core.Net;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Unity.Netcode
{
    /// <summary>
    /// End-to-end 1v1 PvP match flow coordinator connecting <see cref="INetworkMatchTransport"/>,
    /// <see cref="AuthoritativeMatchHost"/> (Host only), <see cref="MatchReplicaClient"/>, and
    /// <see cref="MatchSessionTimers"/> (turn/action clocks, disconnect/reconnect grace, and forfeit -&gt; MatchResult).
    /// </summary>
    public sealed class PvpMatchSessionCoordinator : IDisposable
    {
        private readonly INetworkMatchTransport _transport;
        private readonly AuthoritativeMatchHost _host;
        private readonly MatchReplicaClient _replica;
        private readonly MatchSessionTimers _timers;
        private bool _disposed;

        /// <summary>Gets the underlying transport endpoint.</summary>
        public INetworkMatchTransport Transport => _transport;

        /// <summary>Gets the authoritative host instance (non-null only on the Host endpoint).</summary>
        public AuthoritativeMatchHost Host => _host;

        /// <summary>Gets this peer's deterministic replica client.</summary>
        public MatchReplicaClient Replica => _replica;

        /// <summary>Gets the turn, action, and disconnect-grace timer tracker.</summary>
        public MatchSessionTimers Timers => _timers;

        /// <summary>Gets the current match outcome observed by this peer's replica.</summary>
        public MatchResult MatchResult => _replica.LocalState.MatchResult;

        /// <summary>Gets the number of snapshot+delta resyncs applied by this peer.</summary>
        public int ResyncAppliedCount { get; private set; }

        /// <summary>Gets the most recent rejected command result observed by this peer.</summary>
        public MatchCommandResult LastRejectedResult { get; private set; }

        /// <summary>Raised whenever authoritative <see cref="GameEvent"/>s commit locally for UI playback.</summary>
        public event Action<IReadOnlyList<GameEvent>> OnEventsCommitted;

        /// <summary>Raised when a submitted command is rejected by the authoritative host.</summary>
        public event Action<MatchCommandResult> OnCommandRejected;

        /// <summary>Raised when a snapshot+delta resync package finishes restoring local state.</summary>
        public event Action<MatchResyncPackage, IReadOnlyList<GameEvent>> OnResyncCompleted;

        /// <summary>
        /// Initializes a Host (Seat 0) or Guest (Seat 1) <see cref="PvpMatchSessionCoordinator"/>.
        /// Pass a non-null <paramref name="authoritativeHost"/> for the Host endpoint, or null for Guest endpoints.
        /// </summary>
        public PvpMatchSessionCoordinator(
            INetworkMatchTransport transport,
            MatchReplicaClient replica,
            AuthoritativeMatchHost authoritativeHost = null,
            MatchTimerConfig timerConfig = null)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _replica = replica ?? throw new ArgumentNullException(nameof(replica));
            _host = authoritativeHost;
            _timers = new MatchSessionTimers(timerConfig);

            _transport.OnCommandReceived += HandleHostCommandReceived;
            _transport.OnCommandResultReceived += HandlePeerCommandResultReceived;
            _transport.OnResyncPackageReceived += HandlePeerResyncReceived;
            _transport.OnPeerDisconnected += HandlePeerDisconnected;
            _transport.OnPeerReconnected += HandlePeerReconnected;
        }

        /// <summary>
        /// Submits a local <see cref="PlayerAction"/> wrapped in a signed <see cref="MatchCommandEnvelope"/>.
        /// </summary>
        public void SubmitLocalAction(PlayerAction action)
        {
            MatchCommandEnvelope envelope = _replica.CreateEnvelope(action);
            _transport.SendCommandToHost(envelope);
        }

        /// <summary>
        /// Submits an explicit <see cref="MatchCommandEnvelope"/> (useful for testing tampered/stale envelopes).
        /// </summary>
        public void SubmitRawEnvelope(MatchCommandEnvelope envelope)
        {
            _transport.SendCommandToHost(envelope);
        }

        /// <summary>
        /// Requests an immediate forfeit/concede for the local player slot, resolving to a terminal <see cref="MatchResult"/>.
        /// </summary>
        public void RequestForfeit()
        {
            SubmitLocalAction(PlayerAction.Concede(_replica.LocalPlayerSlot));
        }

        /// <summary>
        /// Advances turn, action inactivity, and disconnect grace timers by <paramref name="deltaMs"/> milliseconds.
        /// On the Host, timer expirations automatically emit authoritative timeout EndTurn or forfeit commands.
        /// </summary>
        public void Tick(int deltaMs)
        {
            if (_replica.LocalState.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            bool isMainPhase = _host != null
                ? _host.CurrentPhase == TurnPhase.Main
                : _replica.LocalState.CurrentPhase == TurnPhase.Main;

            MatchTimerTickResult tick = _timers.Tick(deltaMs, isMainPhase);

            if (_host == null || _host.MatchResult != MatchResult.Ongoing)
            {
                return;
            }

            // Disconnect grace expiration -> authoritative forfeit -> MatchResult.
            if (tick.Player0DisconnectGraceExpired)
            {
                MatchCommandResult forfeitResult = _host.ForceForfeit(0, out MatchCommandEnvelope forfeitEnv);
                if (forfeitResult.IsAccepted)
                {
                    _transport.BroadcastCommandResult(forfeitEnv, forfeitResult);
                }

                return;
            }

            if (tick.Player1DisconnectGraceExpired)
            {
                MatchCommandResult forfeitResult = _host.ForceForfeit(1, out MatchCommandEnvelope forfeitEnv);
                if (forfeitResult.IsAccepted)
                {
                    _transport.BroadcastCommandResult(forfeitEnv, forfeitResult);
                }

                return;
            }

            // Turn or action inactivity expiration -> authoritative EndTurn.
            if ((tick.TurnTimerExpired || tick.ActionTimerExpired) && _host.CurrentPhase == TurnPhase.Main)
            {
                MatchCommandResult timeoutResult = _host.ForceTimeoutEndTurn(out MatchCommandEnvelope timeoutEnv);
                if (timeoutResult.IsAccepted)
                {
                    _timers.ResetForNewTurn();
                    _transport.BroadcastCommandResult(timeoutEnv, timeoutResult);
                }
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _transport.OnCommandReceived -= HandleHostCommandReceived;
            _transport.OnCommandResultReceived -= HandlePeerCommandResultReceived;
            _transport.OnResyncPackageReceived -= HandlePeerResyncReceived;
            _transport.OnPeerDisconnected -= HandlePeerDisconnected;
            _transport.OnPeerReconnected -= HandlePeerReconnected;
        }

        private void HandleHostCommandReceived(MatchCommandEnvelope envelope)
        {
            if (_host == null)
            {
                return;
            }

            int turnCountBefore = _host.GetStateSnapshotCopy().GlobalTurnCount;
            MatchCommandResult result = _host.SubmitCommand(envelope);

            if (result.IsAccepted)
            {
                int turnCountAfter = _host.GetStateSnapshotCopy().GlobalTurnCount;
                if (turnCountAfter != turnCountBefore)
                {
                    _timers.ResetForNewTurn();
                }
                else
                {
                    _timers.ResetActionTimer();
                }
            }

            _transport.BroadcastCommandResult(envelope, result);

            // Automatic snapshot + delta resync when sender is desynced (StateHashMismatch / InvalidSequenceNumber).
            if (!result.IsAccepted && result.RequiresResync && (envelope.PlayerSlot == 0 || envelope.PlayerSlot == 1))
            {
                MatchResyncPackage resync = _host.BuildResyncPackage();
                _transport.SendResyncToPeer(envelope.PlayerSlot, resync);
            }
        }

        private void HandlePeerCommandResultReceived(MatchCommandEnvelope envelope, MatchCommandResult result)
        {
            if (!result.IsAccepted)
            {
                LastRejectedResult = result;
                OnCommandRejected?.Invoke(result);
                return;
            }

            bool applied = _replica.ApplyAuthoritativeResult(envelope, result, out List<GameEvent> localEvents, out bool desyncDetected);
            if (applied)
            {
                if (envelope.PlayerAction.ActionType == PlayerActionType.EndTurn)
                {
                    _timers.ResetForNewTurn();
                }
                else
                {
                    _timers.ResetActionTimer();
                }

                OnEventsCommitted?.Invoke(localEvents);
            }
            else if (desyncDetected && _host != null)
            {
                MatchResyncPackage resync = _host.BuildResyncPackage();
                _transport.SendResyncToPeer(_replica.LocalPlayerSlot, resync);
            }
        }

        private void HandlePeerResyncReceived(MatchResyncPackage package)
        {
            _replica.ApplyResyncPackage(package, out List<GameEvent> replayedEvents);
            ResyncAppliedCount++;
            OnResyncCompleted?.Invoke(package, replayedEvents);
        }

        private void HandlePeerDisconnected(int playerSlot)
        {
            _timers.NotifyPeerDisconnected(playerSlot);
        }

        private void HandlePeerReconnected(int playerSlot)
        {
            _timers.NotifyPeerReconnected(playerSlot);

            // Host immediately pushes snapshot + delta resync to the reconnecting peer.
            if (_host != null && _host.MatchResult == MatchResult.Ongoing)
            {
                MatchResyncPackage resync = _host.BuildResyncPackage();
                _transport.SendResyncToPeer(playerSlot, resync);
            }
        }
    }
}
