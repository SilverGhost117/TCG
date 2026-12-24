using System;
using Aethercrown.Core.Net;

namespace Aethercrown.Unity.Netcode
{
    /// <summary>
    /// Transport-agnostic 1v1 PvP networking contract connecting peer replicas to the authoritative match host.
    /// Implemented by <see cref="LoopbackMatchTransport"/> (deterministic local/test PvP) and
    /// <see cref="UnityNgoRelayMatchTransport"/> (Unity Netcode for GameObjects + Relay).
    /// </summary>
    public interface INetworkMatchTransport
    {
        /// <summary>Gets the human-readable name of this transport backend.</summary>
        string TransportName { get; }

        /// <summary>Gets whether this endpoint is currently connected to the match session.</summary>
        bool IsConnected { get; }

        /// <summary>Gets whether this endpoint is acting as the authoritative Host (Seat 0).</summary>
        bool IsHost { get; }

        /// <summary>Gets this endpoint's assigned player slot (0 = Host/P1, 1 = Guest/P2, -1 = unassigned).</summary>
        int LocalPlayerSlot { get; }

        /// <summary>Gets the active MatchId associated with this transport session.</summary>
        string MatchId { get; }

        /// <summary>Gets the Relay join code when hosted via Relay (empty for loopback).</summary>
        string JoinCode { get; }

        /// <summary>Raised on the Host when any peer submits a <see cref="MatchCommandEnvelope"/>.</summary>
        event Action<MatchCommandEnvelope> OnCommandReceived;

        /// <summary>Raised on peers when the Host broadcasts an authoritative <see cref="MatchCommandResult"/>.</summary>
        event Action<MatchCommandEnvelope, MatchCommandResult> OnCommandResultReceived;

        /// <summary>Raised on a target peer when the Host sends a snapshot + delta <see cref="MatchResyncPackage"/>.</summary>
        event Action<MatchResyncPackage> OnResyncPackageReceived;

        /// <summary>Raised when a peer seat disconnects (arg = playerSlot 0 or 1).</summary>
        event Action<int> OnPeerDisconnected;

        /// <summary>Raised when a disconnected peer seat reconnects (arg = playerSlot 0 or 1).</summary>
        event Action<int> OnPeerReconnected;

        /// <summary>Raised when a transport-level error occurs.</summary>
        event Action<string> OnTransportError;

        /// <summary>Connects this transport endpoint for the specified match and seat slot.</summary>
        void Connect(string matchId, int localPlayerSlot, string joinCode = null);

        /// <summary>Disconnects this transport endpoint cleanly.</summary>
        void Disconnect();

        /// <summary>Sends a client or host <see cref="MatchCommandEnvelope"/> to the authoritative Host.</summary>
        void SendCommandToHost(MatchCommandEnvelope envelope);

        /// <summary>Broadcasts an authoritative <see cref="MatchCommandResult"/> from the Host to all connected peers.</summary>
        void BroadcastCommandResult(MatchCommandEnvelope envelope, MatchCommandResult result);

        /// <summary>Sends an authoritative snapshot + delta <see cref="MatchResyncPackage"/> to a specific peer seat.</summary>
        void SendResyncToPeer(int targetPlayerSlot, MatchResyncPackage package);

        /// <summary>Flushes queued incoming/outgoing transport messages deterministically.</summary>
        void Pump();
    }
}
