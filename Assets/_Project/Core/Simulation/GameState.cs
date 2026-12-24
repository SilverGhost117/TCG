using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Random;

namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Single source of truth for an active Aethercrown match (GDD Section 7.2).
    /// Supports deterministic DeepClone() including RNG state and mid-stack pending trigger queues.
    /// </summary>
    public sealed class GameState
    {
        private readonly PlayerState[] _players;
        private readonly List<QueuedTrigger> _pendingTriggerQueue;

        /// <summary>Gets the deterministic match seed used to initialize the match RNG.</summary>
        public ulong MatchSeed { get; }

        /// <summary>Gets the deterministic, cloneable random provider owned by this match state.</summary>
        public IRandomProvider Random { get; }

        /// <summary>Gets the immutable card database used for token summoning and lookups.</summary>
        public CardDatabase CardDatabase { get; }

        /// <summary>Gets the currently active player seat index (0 or 1).</summary>
        public int ActivePlayerIndex { get; internal set; }

        /// <summary>Gets the seat index (0 or 1) of the player going first.</summary>
        public int FirstPlayerIndex { get; internal set; }

        /// <summary>Gets the total number of turns started across both players.</summary>
        public int GlobalTurnCount { get; internal set; }

        /// <summary>Gets the current phase of the turn lifecycle.</summary>
        public TurnPhase CurrentPhase { get; internal set; }

        /// <summary>Gets the current match outcome.</summary>
        public MatchResult MatchResult { get; internal set; }

        /// <summary>Gets the next monotonic runtime InstanceId to allocate.</summary>
        public int NextInstanceId { get; internal set; }

        /// <summary>Gets the current wave resolution depth of the EffectTriggerStack.</summary>
        public int TriggerResolutionDepth { get; internal set; }

        /// <summary>Gets a read-only view of pending FIFO triggers awaiting resolution.</summary>
        public IReadOnlyList<QueuedTrigger> PendingTriggerQueue => _pendingTriggerQueue;

        internal List<QueuedTrigger> PendingTriggerQueueInternal => _pendingTriggerQueue;

        /// <summary>Gets Player 0 (seat 0).</summary>
        public PlayerState Player0 => _players[0];

        /// <summary>Gets Player 1 (seat 1).</summary>
        public PlayerState Player1 => _players[1];

        /// <summary>Gets the currently active player.</summary>
        public PlayerState ActivePlayer => _players[ActivePlayerIndex];

        /// <summary>Gets the currently inactive (defending) player.</summary>
        public PlayerState InactivePlayer => _players[1 - ActivePlayerIndex];

        /// <summary>
        /// Initializes a new <see cref="GameState"/>.
        /// </summary>
        public GameState(
            ulong matchSeed,
            IRandomProvider random,
            CardDatabase cardDatabase,
            PlayerState player0,
            PlayerState player1,
            int firstPlayerIndex)
        {
            if (random == null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            if (cardDatabase == null)
            {
                throw new ArgumentNullException(nameof(cardDatabase));
            }

            if (player0 == null)
            {
                throw new ArgumentNullException(nameof(player0));
            }

            if (player1 == null)
            {
                throw new ArgumentNullException(nameof(player1));
            }

            if (firstPlayerIndex != 0 && firstPlayerIndex != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(firstPlayerIndex), firstPlayerIndex, "FirstPlayerIndex must be 0 or 1.");
            }

            MatchSeed = matchSeed;
            Random = random;
            CardDatabase = cardDatabase;
            _players = new[] { player0, player1 };
            FirstPlayerIndex = firstPlayerIndex;
            ActivePlayerIndex = firstPlayerIndex;
            GlobalTurnCount = 0;
            CurrentPhase = TurnPhase.Mulligan;
            MatchResult = MatchResult.Ongoing;
            NextInstanceId = 1;
            TriggerResolutionDepth = 0;
            _pendingTriggerQueue = new List<QueuedTrigger>(16);
        }

        private GameState(GameState source)
        {
            MatchSeed = source.MatchSeed;
            Random = source.Random.Clone();
            CardDatabase = source.CardDatabase;
            _players = new[]
            {
                source._players[0].DeepClone(),
                source._players[1].DeepClone()
            };
            FirstPlayerIndex = source.FirstPlayerIndex;
            ActivePlayerIndex = source.ActivePlayerIndex;
            GlobalTurnCount = source.GlobalTurnCount;
            CurrentPhase = source.CurrentPhase;
            MatchResult = source.MatchResult;
            NextInstanceId = source.NextInstanceId;
            TriggerResolutionDepth = source.TriggerResolutionDepth;

            _pendingTriggerQueue = new List<QueuedTrigger>(source._pendingTriggerQueue.Count);
            for (int i = 0; i < source._pendingTriggerQueue.Count; i++)
            {
                _pendingTriggerQueue.Add(source._pendingTriggerQueue[i]);
            }
        }

        /// <summary>
        /// Gets the <see cref="PlayerState"/> for seat 0 or 1.
        /// </summary>
        public PlayerState GetPlayer(int playerId)
        {
            if (playerId != 0 && playerId != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(playerId), playerId, "PlayerId must be 0 or 1.");
            }

            return _players[playerId];
        }

        /// <summary>
        /// Gets the opposing <see cref="PlayerState"/> for seat 0 or 1.
        /// </summary>
        public PlayerState GetOpponent(int playerId)
        {
            if (playerId != 0 && playerId != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(playerId), playerId, "PlayerId must be 0 or 1.");
            }

            return _players[1 - playerId];
        }

        /// <summary>
        /// Finds a live <see cref="CardInstance"/> across either player's zones by InstanceId.
        /// </summary>
        public CardInstance FindCardByInstanceId(int instanceId)
        {
            if (instanceId <= 0)
            {
                return null;
            }

            CardInstance found = _players[0].FindCardInAnyZone(instanceId);
            return found ?? _players[1].FindCardInAnyZone(instanceId);
        }

        internal CardInstance CreateCardInstance(int ownerPlayerId, CardData definition, CardZone zone)
        {
            int id = NextInstanceId;
            NextInstanceId++;
            return new CardInstance(id, ownerPlayerId, definition, zone);
        }

        /// <summary>
        /// Creates a complete independent deep clone of the entire match state, including RNG state
        /// and any in-flight triggers queued inside <see cref="PendingTriggerQueue"/>.
        /// </summary>
        public GameState DeepClone()
        {
            return new GameState(this);
        }
    }
}
