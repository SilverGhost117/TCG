using System;
using System.Collections.Generic;
using Aethercrown.Core.Net;

namespace Aethercrown.Unity.Netcode
{
    /// <summary>
    /// Deterministic in-memory 1v1 PvP loopback hub connecting a Host endpoint (Slot 0)
    /// and a Guest endpoint (Slot 1). Supports explicit message pumping, simulated packet suppression
    /// for desync tests, and simulated disconnect/reconnect events.
    /// </summary>
    public sealed class LoopbackMatchNetwork
    {
        private readonly LoopbackMatchTransport[] _endpoints = new LoopbackMatchTransport[2];
        private readonly Queue<Action> _deliveryQueue = new Queue<Action>();

        /// <summary>Gets or sets whether broadcasts to a specific seat are temporarily dropped (for desync testing).</summary>
        public bool DropBroadcastsToSlot1 { get; set; }

        /// <summary>Gets the Host (Slot 0) loopback endpoint.</summary>
        public LoopbackMatchTransport HostEndpoint => _endpoints[0];

        /// <summary>Gets the Guest (Slot 1) loopback endpoint.</summary>
        public LoopbackMatchTransport GuestEndpoint => _endpoints[1];

        /// <summary>
        /// Initializes a new <see cref="LoopbackMatchNetwork"/> with linked Slot 0 (Host) and Slot 1 (Guest) transports.
        /// </summary>
        public LoopbackMatchNetwork()
        {
            _endpoints[0] = new LoopbackMatchTransport(this, isHost: true);
            _endpoints[1] = new LoopbackMatchTransport(this, isHost: false);
        }

        /// <summary>
        /// Connects both endpoints to the same match.
        /// </summary>
        public void ConnectBoth(string matchId)
        {
            _endpoints[0].Connect(matchId, 0);
            _endpoints[1].Connect(matchId, 1);
        }

        /// <summary>
        /// Simulates an abrupt network disconnect for <paramref name="playerSlot"/> without closing the match.
        /// </summary>
        public void SimulateDisconnect(int playerSlot)
        {
            ValidateSlot(playerSlot);
            _endpoints[playerSlot].SetConnectedInternal(false);
            EnqueueDelivery(() =>
            {
                for (int i = 0; i < 2; i++)
                {
                    if (_endpoints[i].IsConnected || i == 0)
                    {
                        _endpoints[i].RaisePeerDisconnected(playerSlot);
                    }
                }
            });
        }

        /// <summary>
        /// Simulates <paramref name="playerSlot"/> reconnecting to the match session.
        /// </summary>
        public void SimulateReconnect(int playerSlot)
        {
            ValidateSlot(playerSlot);
            _endpoints[playerSlot].SetConnectedInternal(true);
            EnqueueDelivery(() =>
            {
                for (int i = 0; i < 2; i++)
                {
                    if (_endpoints[i].IsConnected)
                    {
                        _endpoints[i].RaisePeerReconnected(playerSlot);
                    }
                }
            });
        }

        /// <summary>
        /// Flushes all queued loopback messages in strict FIFO order (including cascading responses).
        /// </summary>
        public void PumpAll()
        {
            int safety = 0;
            while (_deliveryQueue.Count > 0)
            {
                Action delivery = _deliveryQueue.Dequeue();
                delivery();
                safety++;
                if (safety > 10000)
                {
                    throw new InvalidOperationException("LoopbackMatchNetwork.PumpAll exceeded safety limit.");
                }
            }
        }

        internal void RouteCommandToHost(MatchCommandEnvelope envelope)
        {
            EnqueueDelivery(() =>
            {
                if (_endpoints[0] != null && _endpoints[0].IsConnected)
                {
                    _endpoints[0].RaiseCommandReceived(envelope);
                }
            });
        }

        internal void RouteBroadcastResult(MatchCommandEnvelope envelope, MatchCommandResult result)
        {
            EnqueueDelivery(() =>
            {
                for (int slot = 0; slot < 2; slot++)
                {
                    if (slot == 1 && DropBroadcastsToSlot1)
                    {
                        continue;
                    }

                    LoopbackMatchTransport endpoint = _endpoints[slot];
                    if (endpoint != null && endpoint.IsConnected)
                    {
                        endpoint.RaiseCommandResultReceived(envelope, result);
                    }
                }
            });
        }

        internal void RouteResyncToPeer(int targetPlayerSlot, MatchResyncPackage package)
        {
            ValidateSlot(targetPlayerSlot);
            EnqueueDelivery(() =>
            {
                LoopbackMatchTransport endpoint = _endpoints[targetPlayerSlot];
                if (endpoint != null && endpoint.IsConnected)
                {
                    endpoint.RaiseResyncPackageReceived(package);
                }
            });
        }

        private void EnqueueDelivery(Action action)
        {
            _deliveryQueue.Enqueue(action);
        }

        private static void ValidateSlot(int slot)
        {
            if (slot != 0 && slot != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(slot), "Player slot must be 0 or 1.");
            }
        }
    }

    /// <summary>
    /// Single peer endpoint backed by <see cref="LoopbackMatchNetwork"/>.
    /// </summary>
    public sealed class LoopbackMatchTransport : INetworkMatchTransport
    {
        private readonly LoopbackMatchNetwork _network;

        /// <inheritdoc />
        public string TransportName => "Loopback";

        /// <inheritdoc />
        public bool IsConnected { get; private set; }

        /// <inheritdoc />
        public bool IsHost { get; }

        /// <inheritdoc />
        public int LocalPlayerSlot { get; private set; } = -1;

        /// <inheritdoc />
        public string MatchId { get; private set; } = string.Empty;

        /// <inheritdoc />
        public string JoinCode => string.Empty;

        /// <inheritdoc />
        public event Action<MatchCommandEnvelope> OnCommandReceived;

        /// <inheritdoc />
        public event Action<MatchCommandEnvelope, MatchCommandResult> OnCommandResultReceived;

        /// <inheritdoc />
        public event Action<MatchResyncPackage> OnResyncPackageReceived;

        /// <inheritdoc />
        public event Action<int> OnPeerDisconnected;

        /// <inheritdoc />
        public event Action<int> OnPeerReconnected;

        /// <inheritdoc />
        public event Action<string> OnTransportError;

        internal LoopbackMatchTransport(LoopbackMatchNetwork network, bool isHost)
        {
            _network = network ?? throw new ArgumentNullException(nameof(network));
            IsHost = isHost;
        }

        /// <inheritdoc />
        public void Connect(string matchId, int localPlayerSlot, string joinCode = null)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                OnTransportError?.Invoke("MatchId cannot be empty.");
                return;
            }

            if (localPlayerSlot != 0 && localPlayerSlot != 1)
            {
                OnTransportError?.Invoke("LocalPlayerSlot must be 0 or 1.");
                return;
            }

            MatchId = matchId.Trim();
            LocalPlayerSlot = localPlayerSlot;
            IsConnected = true;
        }

        /// <inheritdoc />
        public void Disconnect()
        {
            if (!IsConnected)
            {
                return;
            }

            int slot = LocalPlayerSlot;
            IsConnected = false;
            if (slot == 0 || slot == 1)
            {
                _network.SimulateDisconnect(slot);
            }
        }

        /// <inheritdoc />
        public void SendCommandToHost(MatchCommandEnvelope envelope)
        {
            if (!IsConnected)
            {
                OnTransportError?.Invoke("Cannot send command while LoopbackMatchTransport is disconnected.");
                return;
            }

            _network.RouteCommandToHost(envelope);
        }

        /// <inheritdoc />
        public void BroadcastCommandResult(MatchCommandEnvelope envelope, MatchCommandResult result)
        {
            if (!IsHost)
            {
                OnTransportError?.Invoke("Only the Host endpoint may broadcast command results.");
                return;
            }

            _network.RouteBroadcastResult(envelope, result);
        }

        /// <inheritdoc />
        public void SendResyncToPeer(int targetPlayerSlot, MatchResyncPackage package)
        {
            if (!IsHost)
            {
                OnTransportError?.Invoke("Only the Host endpoint may send resync packages.");
                return;
            }

            _network.RouteResyncToPeer(targetPlayerSlot, package);
        }

        /// <inheritdoc />
        public void Pump()
        {
            _network.PumpAll();
        }

        internal void SetConnectedInternal(bool connected)
        {
            IsConnected = connected;
        }

        internal void RaiseCommandReceived(MatchCommandEnvelope envelope) => OnCommandReceived?.Invoke(envelope);

        internal void RaiseCommandResultReceived(MatchCommandEnvelope envelope, MatchCommandResult result) =>
            OnCommandResultReceived?.Invoke(envelope, result);

        internal void RaiseResyncPackageReceived(MatchResyncPackage package) => OnResyncPackageReceived?.Invoke(package);

        internal void RaisePeerDisconnected(int playerSlot) => OnPeerDisconnected?.Invoke(playerSlot);

        internal void RaisePeerReconnected(int playerSlot) => OnPeerReconnected?.Invoke(playerSlot);
    }
}
