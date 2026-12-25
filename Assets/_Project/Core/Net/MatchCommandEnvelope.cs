using System;
using Aethercrown.Core.Simulation;

namespace Aethercrown.Core.Net
{
    /// <summary>
    /// Immutable authoritative command envelope sent from a peer to the match host.
    /// Carries MatchId, monotonic sequence number, player seat slot, <see cref="PlayerAction"/>,
    /// and the sender's pre-action <see cref="ExpectedStateHash"/> for desync detection.
    /// </summary>
    public sealed class MatchCommandEnvelope
    {
        /// <summary>Sentinel hash value indicating the sender does not assert a pre-action state hash.</summary>
        public const ulong AnyStateHash = 0UL;

        /// <summary>Gets the unique match identifier.</summary>
        public string MatchId { get; }

        /// <summary>Gets the 1-based strictly monotonic command sequence number.</summary>
        public int Seq { get; }

        /// <summary>Gets the submitting player's seat slot (0 or 1).</summary>
        public int PlayerSlot { get; }

        /// <summary>Gets the underlying deterministic <see cref="PlayerAction"/>.</summary>
        public PlayerAction PlayerAction { get; }

        /// <summary>Gets the sender's expected pre-action state hash (or <see cref="AnyStateHash"/>).</summary>
        public ulong ExpectedStateHash { get; }

        /// <summary>
        /// Gets the deterministic 64-bit FNV-1a hash of this envelope and its full <see cref="PlayerAction"/>
        /// payload (including <see cref="PlayerAction.SpendSoulChoice"/>).
        /// </summary>
        public ulong EnvelopeHash { get; }

        /// <summary>
        /// Initializes a new immutable <see cref="MatchCommandEnvelope"/>.
        /// </summary>
        public MatchCommandEnvelope(
            string matchId,
            int seq,
            int playerSlot,
            PlayerAction playerAction,
            ulong expectedStateHash)
        {
            if (string.IsNullOrWhiteSpace(matchId))
            {
                throw new ArgumentException("MatchId cannot be null or whitespace.", nameof(matchId));
            }

            if (playerAction == null)
            {
                throw new ArgumentNullException(nameof(playerAction));
            }

            MatchId = matchId.Trim();
            Seq = seq;
            PlayerSlot = playerSlot;
            PlayerAction = playerAction;
            ExpectedStateHash = expectedStateHash;
            EnvelopeHash = GameStateHasher.ComputeEnvelopeHash(this);
        }
    }
}
