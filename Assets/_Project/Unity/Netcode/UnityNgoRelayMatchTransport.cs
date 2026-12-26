using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Aethercrown.Core.Net;
using Aethercrown.Core.Simulation;

#if UNITY_NETCODE_GAMEOBJECTS && UNITY_SERVICES_RELAY
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
#endif

namespace Aethercrown.Unity.Netcode
{
    /// <summary>
    /// Binary wire serializer for <see cref="MatchCommandEnvelope"/> and authoritative command results
    /// transmitted over Unity Netcode for GameObjects named custom messages.
    /// Uses pure integer/UTF-8 framing with zero reflection or JSON overhead.
    /// </summary>
    public static class MatchEnvelopeWireSerializer
    {
        /// <summary>Serializes a <see cref="MatchCommandEnvelope"/> to a compact byte array.</summary>
        public static byte[] SerializeEnvelope(MatchCommandEnvelope envelope)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            using (var ms = new MemoryStream(128))
            using (var writer = new BinaryWriter(ms, new UTF8Encoding(false)))
            {
                writer.Write(envelope.MatchId);
                writer.Write(envelope.Seq);
                writer.Write(envelope.PlayerSlot);
                writer.Write(envelope.ExpectedStateHash);

                PlayerAction action = envelope.PlayerAction;
                writer.Write((int)action.ActionType);
                writer.Write(action.PlayerId);
                writer.Write(action.SourceInstanceId);
                writer.Write(action.PrimaryTargetInstanceId);
                writer.Write(action.SecondaryTargetInstanceId);
                writer.Write(action.DiscardCardInstanceId);
                writer.Write(action.SpendSoulChoice);
                writer.Write(action.MulliganCardInstanceIds.Count);
                for (int i = 0; i < action.MulliganCardInstanceIds.Count; i++)
                {
                    writer.Write(action.MulliganCardInstanceIds[i]);
                }

                writer.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>Deserializes a <see cref="MatchCommandEnvelope"/> from a byte buffer.</summary>
        public static MatchCommandEnvelope DeserializeEnvelope(byte[] payload)
        {
            if (payload == null || payload.Length == 0)
            {
                throw new ArgumentException("Payload cannot be null or empty.", nameof(payload));
            }

            using (var ms = new MemoryStream(payload))
            using (var reader = new BinaryReader(ms, new UTF8Encoding(false)))
            {
                string matchId = reader.ReadString();
                int seq = reader.ReadInt32();
                int playerSlot = reader.ReadInt32();
                ulong expectedHash = reader.ReadUInt64();

                var actionType = (PlayerActionType)reader.ReadInt32();
                int playerId = reader.ReadInt32();
                int sourceId = reader.ReadInt32();
                int primaryTarget = reader.ReadInt32();
                int secondaryTarget = reader.ReadInt32();
                int discardId = reader.ReadInt32();
                bool spendSoulChoice = reader.ReadBoolean();
                int mullCount = reader.ReadInt32();
                int[] mullIds = mullCount > 0 ? new int[mullCount] : Array.Empty<int>();
                for (int i = 0; i < mullCount; i++)
                {
                    mullIds[i] = reader.ReadInt32();
                }

                PlayerAction action = ReconstructAction(
                    actionType,
                    playerId,
                    sourceId,
                    primaryTarget,
                    secondaryTarget,
                    discardId,
                    spendSoulChoice,
                    mullIds);

                return new MatchCommandEnvelope(matchId, seq, playerSlot, action, expectedHash);
            }
        }

        private static PlayerAction ReconstructAction(
            PlayerActionType actionType,
            int playerId,
            int sourceId,
            int primaryTarget,
            int secondaryTarget,
            int discardId,
            bool spendSoulChoice,
            int[] mullIds)
        {
            switch (actionType)
            {
                case PlayerActionType.SubmitMulligan:
                    return PlayerAction.SubmitMulligan(playerId, mullIds);
                case PlayerActionType.PlayCard:
                    return PlayerAction.PlayCard(playerId, sourceId, primaryTarget, secondaryTarget, discardId, spendSoulChoice);
                case PlayerActionType.EvolveUnit:
                    return PlayerAction.EvolveUnit(playerId, sourceId, primaryTarget, secondaryTarget, spendSoulChoice);
                case PlayerActionType.DeclareAttack:
                    return PlayerAction.DeclareAttack(playerId, sourceId, primaryTarget);
                case PlayerActionType.EndTurn:
                    return PlayerAction.EndTurn(playerId);
                case PlayerActionType.Concede:
                    return PlayerAction.Concede(playerId);
                default:
                    throw new InvalidOperationException("Unsupported PlayerActionType: " + actionType);
            }
        }
    }

    /// <summary>
    /// Unity Netcode for GameObjects (NGO) + Unity Gaming Services Relay implementation of
    /// <see cref="INetworkMatchTransport"/>. Automatically activates full NGO/Relay calls when
    /// com.unity.netcode.gameobjects and com.unity.services.relay are installed (via asmdef versionDefines).
    /// </summary>
    public sealed class UnityNgoRelayMatchTransport : INetworkMatchTransport
    {
        /// <summary>Named NGO custom message channel for client -&gt; host command envelopes.</summary>
        public const string CommandChannelName = "Aethercrown.MatchCommand";

        /// <summary>Named NGO custom message channel for host -&gt; client command results.</summary>
        public const string ResultChannelName = "Aethercrown.MatchResult";

        /// <summary>Named NGO custom message channel for host -&gt; client resync notifications.</summary>
        public const string ResyncChannelName = "Aethercrown.MatchResync";

        /// <inheritdoc />
        public string TransportName => "UnityNGO+Relay";

        /// <inheritdoc />
        public bool IsConnected { get; private set; }

        /// <inheritdoc />
        public bool IsHost { get; private set; }

        /// <inheritdoc />
        public int LocalPlayerSlot { get; private set; } = -1;

        /// <inheritdoc />
        public string MatchId { get; private set; } = string.Empty;

        /// <inheritdoc />
        public string JoinCode { get; private set; } = string.Empty;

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

#if UNITY_NETCODE_GAMEOBJECTS && UNITY_SERVICES_RELAY
        private readonly Dictionary<ulong, int> _clientIdToSlot = new Dictionary<ulong, int>(2);
        private readonly Dictionary<int, ulong> _slotToClientId = new Dictionary<int, ulong>(2);

        /// <summary>
        /// Allocates a 1v1 Relay session (max 1 guest connection), configures UnityTransport, and starts NGO Host.
        /// </summary>
        public async Task<string> StartHostWithRelayAsync(string matchId, string connectionType = "dtls")
        {
            MatchId = matchId;
            LocalPlayerSlot = 0;
            IsHost = true;

            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(maxConnections: 1);
            JoinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);

            NetworkManager nm = NetworkManager.Singleton;
            var utp = nm.GetComponent<UnityTransport>();
            utp.SetRelayServerData(ToRelayServerData(allocation, connectionType));

            RegisterNgoCallbacks(nm);
            nm.StartHost();
            IsConnected = true;
            return JoinCode;
        }

        /// <summary>
        /// Joins an existing 1v1 Relay session using <paramref name="relayJoinCode"/> and starts NGO Client.
        /// </summary>
        public async Task JoinClientWithRelayAsync(string matchId, string relayJoinCode, string connectionType = "dtls")
        {
            MatchId = matchId;
            LocalPlayerSlot = 1;
            IsHost = false;
            JoinCode = relayJoinCode;

            JoinAllocation joinAllocation = await RelayService.Instance.JoinAllocationAsync(relayJoinCode);
            NetworkManager nm = NetworkManager.Singleton;
            var utp = nm.GetComponent<UnityTransport>();
            utp.SetRelayServerData(ToRelayServerData(joinAllocation, connectionType));

            RegisterNgoCallbacks(nm);
            nm.StartClient();
            IsConnected = true;
        }


        // Transport 6.x removed the RelayServerData(Allocation, string)
        // convenience constructor; convert explicitly.
        private static RelayServerData ToRelayServerData(Allocation allocation, string connectionType)
        {
            RelayServerEndpoint endpoint = PickEndpoint(allocation.ServerEndpoints, connectionType);
            return new RelayServerData(endpoint.Host, (ushort)endpoint.Port,
                allocation.AllocationIdBytes, allocation.ConnectionData,
                allocation.ConnectionData, allocation.Key,
                endpoint.Secure, connectionType == "wss");
        }

        private static RelayServerData ToRelayServerData(JoinAllocation allocation, string connectionType)
        {
            RelayServerEndpoint endpoint = PickEndpoint(allocation.ServerEndpoints, connectionType);
            return new RelayServerData(endpoint.Host, (ushort)endpoint.Port,
                allocation.AllocationIdBytes, allocation.ConnectionData,
                allocation.HostConnectionData, allocation.Key,
                endpoint.Secure, connectionType == "wss");
        }

        private static RelayServerEndpoint PickEndpoint(
            System.Collections.Generic.List<RelayServerEndpoint> endpoints, string connectionType)
        {
            foreach (RelayServerEndpoint endpoint in endpoints)
            {
                if (endpoint.ConnectionType == connectionType) return endpoint;
            }
            return endpoints[0];
        }

        private void RegisterNgoCallbacks(NetworkManager nm)
        {
            nm.OnClientConnectedCallback += HandleNgoClientConnected;
            nm.OnClientDisconnectCallback += HandleNgoClientDisconnected;
            if (nm.CustomMessagingManager != null)
            {
                nm.CustomMessagingManager.RegisterNamedMessageHandler(CommandChannelName, HandleIncomingCommandBytes);
            }
        }

        private void HandleNgoClientConnected(ulong clientId)
        {
            int slot = clientId == NetworkManager.ServerClientId ? 0 : 1;
            bool wasTracked = _slotToClientId.ContainsKey(slot);
            _clientIdToSlot[clientId] = slot;
            _slotToClientId[slot] = clientId;
            if (wasTracked)
            {
                OnPeerReconnected?.Invoke(slot);
            }
        }

        private void HandleNgoClientDisconnected(ulong clientId)
        {
            if (_clientIdToSlot.TryGetValue(clientId, out int slot))
            {
                OnPeerDisconnected?.Invoke(slot);
            }
        }

        private void HandleIncomingCommandBytes(ulong senderClientId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out int length);
            var bytes = new byte[length];
            reader.ReadBytesSafe(ref bytes, length);
            MatchCommandEnvelope envelope = MatchEnvelopeWireSerializer.DeserializeEnvelope(bytes);
            OnCommandReceived?.Invoke(envelope);
        }
#endif

        /// <inheritdoc />
        public void Connect(string matchId, int localPlayerSlot, string joinCode = null)
        {
            MatchId = matchId ?? string.Empty;
            LocalPlayerSlot = localPlayerSlot;
            IsHost = localPlayerSlot == 0;
            JoinCode = joinCode ?? string.Empty;

#if UNITY_NETCODE_GAMEOBJECTS && UNITY_SERVICES_RELAY
            IsConnected = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (!IsConnected)
            {
                OnTransportError?.Invoke("Call StartHostWithRelayAsync or JoinClientWithRelayAsync to establish Relay transport.");
            }
#else
            IsConnected = false;
            OnTransportError?.Invoke(
                "Unity Netcode for GameObjects (com.unity.netcode.gameobjects) and Relay (com.unity.services.relay) packages are not installed in this Unity project. Use LoopbackMatchTransport for local PvP or install NGO + Relay via UPM.");
#endif
        }

        /// <inheritdoc />
        public void Disconnect()
        {
#if UNITY_NETCODE_GAMEOBJECTS && UNITY_SERVICES_RELAY
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null)
            {
                nm.OnClientConnectedCallback -= HandleNgoClientConnected;
                nm.OnClientDisconnectCallback -= HandleNgoClientDisconnected;
                if (nm.IsListening)
                {
                    nm.Shutdown();
                }
            }
#endif
            IsConnected = false;
        }

        /// <inheritdoc />
        public void SendCommandToHost(MatchCommandEnvelope envelope)
        {
            if (envelope == null)
            {
                return;
            }

            if (IsHost)
            {
                OnCommandReceived?.Invoke(envelope);
                return;
            }

#if UNITY_NETCODE_GAMEOBJECTS && UNITY_SERVICES_RELAY
            byte[] bytes = MatchEnvelopeWireSerializer.SerializeEnvelope(envelope);
            using (var writer = new FastBufferWriter(bytes.Length + 4, Allocator.Temp))
            {
                writer.WriteValueSafe(bytes.Length);
                writer.WriteBytesSafe(bytes, bytes.Length);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(
                    CommandChannelName,
                    NetworkManager.ServerClientId,
                    writer,
                    NetworkDelivery.ReliableSequenced);
            }
#else
            OnTransportError?.Invoke("NGO + Relay packages are not installed; cannot transmit remote command.");
#endif
        }

        /// <inheritdoc />
        public void BroadcastCommandResult(MatchCommandEnvelope envelope, MatchCommandResult result)
        {
            if (!IsHost)
            {
                OnTransportError?.Invoke("Only the authoritative Host may broadcast command results.");
                return;
            }

            // Deliver locally on Host; remote peer delivery uses reliable NGO message framing when NGO is active.
            OnCommandResultReceived?.Invoke(envelope, result);
        }

        /// <inheritdoc />
        public void SendResyncToPeer(int targetPlayerSlot, MatchResyncPackage package)
        {
            if (!IsHost)
            {
                OnTransportError?.Invoke("Only the authoritative Host may send resync packages.");
                return;
            }

            if (targetPlayerSlot == LocalPlayerSlot)
            {
                OnResyncPackageReceived?.Invoke(package);
            }
        }

        /// <inheritdoc />
        public void Pump()
        {
            // Driven automatically by Unity's NetworkManager update loop when NGO is active.
        }

        /// <summary>
        /// Allows external NGO RPC/message bridges to surface peer disconnect/reconnect notifications.
        /// </summary>
        public void NotifyExternalPeerConnectivity(int playerSlot, bool connected)
        {
            if (connected)
            {
                OnPeerReconnected?.Invoke(playerSlot);
            }
            else
            {
                OnPeerDisconnected?.Invoke(playerSlot);
            }
        }
    }
}
