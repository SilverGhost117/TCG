using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;

namespace Aethercrown.Core.Simulation
{
    /// <summary>
    /// Complete mutable per-player match state (GDD Section 2.2, 2.3, 4.1, and 7.2).
    /// Supports deterministic DeepClone() with fixed 5-slot Board and 9-card Hand cap.
    /// </summary>
    public sealed class PlayerState
    {
        /// <summary>Fixed number of battlefield slots per player (Slot 0..4).</summary>
        public const int BoardCapacity = 5;

        /// <summary>Maximum number of cards in hand before overflow cards are burned to Graveyard.</summary>
        public const int MaxHandSize = 9;

        /// <summary>Starting and default maximum Leader HP.</summary>
        public const int StartingLeaderHealth = 20;

        /// <summary>Hard upper cap for both permanent MaxMana and temporary CurrentMana.</summary>
        public const int HardMaxMana = 10;

        private readonly CardInstance[] _board;
        private readonly List<CardInstance> _deck;
        private readonly List<CardInstance> _hand;
        private readonly List<CardInstance> _graveyard;
        private readonly List<CardInstance> _banished;

        /// <summary>Gets the player seat index (0 or 1).</summary>
        public int PlayerId { get; }

        /// <summary>Gets the chosen Sovereign Main Faction for this player.</summary>
        public Faction MainFaction { get; }

        /// <summary>Gets the current Leader HP.</summary>
        public int LeaderHealth { get; internal set; }

        /// <summary>Gets the maximum Leader HP (default 20).</summary>
        public int MaxLeaderHealth { get; internal set; }

        /// <summary>Gets the currently available Mana for this turn.</summary>
        public int CurrentMana { get; internal set; }

        /// <summary>Gets the player's permanent Max Mana (0..10).</summary>
        public int MaxMana { get; internal set; }

        /// <summary>Gets the remaining Evolution Points.</summary>
        public int CurrentEP { get; internal set; }

        /// <summary>Gets the maximum Evolution Points (2 for P1, 3 for P2).</summary>
        public int MaxEP { get; internal set; }

        /// <summary>Gets the turn number on which manual Evolution unlocks (5 for P1, 4 for P2).</summary>
        public int EvoUnlockTurn { get; internal set; }

        /// <summary>Gets whether the player has already performed their 1 manual Evolution this turn.</summary>
        public bool HasManuallyEvolvedThisTurn { get; internal set; }

        /// <summary>Gets whether the player has submitted their opening mulligan selection.</summary>
        public bool HasSubmittedMulligan { get; internal set; }

        /// <summary>Gets this player's personal turn counter (1, 2, 3...).</summary>
        public int TurnNumber { get; internal set; }

        /// <summary>Gets the number of cards played during the current turn (Flourish).</summary>
        public int CardsPlayedThisTurn { get; internal set; }

        /// <summary>Gets the total number of allied units summoned this match (Rally).</summary>
        public int TotalUnitsSummoned { get; internal set; }

        /// <summary>Gets the current Graveyard energy counter (Soulcraft).</summary>
        public int SoulCount { get; internal set; }

        /// <summary>Gets a read-only view of the fixed 5 battlefield slots (null indicates an empty slot).</summary>
        public IReadOnlyList<CardInstance> Board { get; }

        /// <summary>Gets a read-only view of the ordered Deck (index 0 is top of deck).</summary>
        public IReadOnlyList<CardInstance> Deck => _deck;

        /// <summary>Gets a read-only view of the Hand (max 9 cards).</summary>
        public IReadOnlyList<CardInstance> Hand => _hand;

        /// <summary>Gets a read-only view of the Graveyard (Crypt).</summary>
        public IReadOnlyList<CardInstance> Graveyard => _graveyard;

        /// <summary>Gets a read-only view of the Banished (Void) zone.</summary>
        public IReadOnlyList<CardInstance> Banished => _banished;

        internal CardInstance[] BoardInternal => _board;
        internal List<CardInstance> DeckInternal => _deck;
        internal List<CardInstance> HandInternal => _hand;
        internal List<CardInstance> GraveyardInternal => _graveyard;
        internal List<CardInstance> BanishedInternal => _banished;

        /// <summary>
        /// Initializes a new <see cref="PlayerState"/> at Match Setup (0/0 Mana, 20/20 HP).
        /// </summary>
        public PlayerState(int playerId, Faction mainFaction, int maxEP, int evoUnlockTurn)
        {
            if (playerId != 0 && playerId != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(playerId), playerId, "PlayerId must be 0 or 1.");
            }

            PlayerId = playerId;
            MainFaction = mainFaction;
            LeaderHealth = StartingLeaderHealth;
            MaxLeaderHealth = StartingLeaderHealth;
            CurrentMana = 0;
            MaxMana = 0;
            CurrentEP = maxEP;
            MaxEP = maxEP;
            EvoUnlockTurn = evoUnlockTurn;
            HasManuallyEvolvedThisTurn = false;
            HasSubmittedMulligan = false;
            TurnNumber = 0;
            CardsPlayedThisTurn = 0;
            TotalUnitsSummoned = 0;
            SoulCount = 0;

            _board = new CardInstance[BoardCapacity];
            Board = Array.AsReadOnly(_board);
            _deck = new List<CardInstance>(40);
            _hand = new List<CardInstance>(MaxHandSize);
            _graveyard = new List<CardInstance>(16);
            _banished = new List<CardInstance>(8);
        }

        private PlayerState(PlayerState source)
        {
            PlayerId = source.PlayerId;
            MainFaction = source.MainFaction;
            LeaderHealth = source.LeaderHealth;
            MaxLeaderHealth = source.MaxLeaderHealth;
            CurrentMana = source.CurrentMana;
            MaxMana = source.MaxMana;
            CurrentEP = source.CurrentEP;
            MaxEP = source.MaxEP;
            EvoUnlockTurn = source.EvoUnlockTurn;
            HasManuallyEvolvedThisTurn = source.HasManuallyEvolvedThisTurn;
            HasSubmittedMulligan = source.HasSubmittedMulligan;
            TurnNumber = source.TurnNumber;
            CardsPlayedThisTurn = source.CardsPlayedThisTurn;
            TotalUnitsSummoned = source.TotalUnitsSummoned;
            SoulCount = source.SoulCount;

            _board = new CardInstance[BoardCapacity];
            for (int i = 0; i < BoardCapacity; i++)
            {
                if (source._board[i] != null)
                {
                    _board[i] = source._board[i].DeepClone();
                }
            }

            Board = Array.AsReadOnly(_board);
            _deck = CloneList(source._deck);
            _hand = CloneList(source._hand);
            _graveyard = CloneList(source._graveyard);
            _banished = CloneList(source._banished);
        }

        /// <summary>
        /// Returns the lowest empty board slot index (0..4), or -1 if the board is full.
        /// </summary>
        public int FindFirstEmptyBoardSlot()
        {
            for (int i = 0; i < BoardCapacity; i++)
            {
                if (_board[i] == null)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Returns true if at least one of the 5 board slots is empty.
        /// </summary>
        public bool HasEmptyBoardSlot()
        {
            return FindFirstEmptyBoardSlot() >= 0;
        }

        /// <summary>
        /// Returns the number of currently occupied board slots.
        /// </summary>
        public int GetOccupiedBoardCount()
        {
            int count = 0;
            for (int i = 0; i < BoardCapacity; i++)
            {
                if (_board[i] != null)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Searches the player's Board for a card with the given <paramref name="instanceId"/>.
        /// </summary>
        public CardInstance FindCardOnBoard(int instanceId)
        {
            for (int i = 0; i < BoardCapacity; i++)
            {
                CardInstance slot = _board[i];
                if (slot != null && slot.InstanceId == instanceId)
                {
                    return slot;
                }
            }

            return null;
        }

        /// <summary>
        /// Searches the player's Hand for a card with the given <paramref name="instanceId"/>.
        /// </summary>
        public CardInstance FindCardInHand(int instanceId)
        {
            for (int i = 0; i < _hand.Count; i++)
            {
                if (_hand[i].InstanceId == instanceId)
                {
                    return _hand[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Returns true if this player controls at least one live attackable Unit with Ward (non-Stealth).
        /// </summary>
        public bool HasActiveWardUnit()
        {
            for (int i = 0; i < BoardCapacity; i++)
            {
                CardInstance unit = _board[i];
                if (unit != null
                    && unit.Definition.CardType == CardType.Unit
                    && unit.HasKeyword(KeywordMask.Ward)
                    && !unit.HasKeyword(KeywordMask.Stealth))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Searches all zones owned by this player for the specified <paramref name="instanceId"/>.
        /// </summary>
        public CardInstance FindCardInAnyZone(int instanceId)
        {
            CardInstance found = FindCardOnBoard(instanceId);
            if (found != null)
            {
                return found;
            }

            found = FindCardInHand(instanceId);
            if (found != null)
            {
                return found;
            }

            found = FindInList(_deck, instanceId);
            if (found != null)
            {
                return found;
            }

            found = FindInList(_graveyard, instanceId);
            if (found != null)
            {
                return found;
            }

            return FindInList(_banished, instanceId);
        }

        /// <summary>
        /// Creates an independent deep clone of this <see cref="PlayerState"/>.
        /// </summary>
        public PlayerState DeepClone()
        {
            return new PlayerState(this);
        }

        private static CardInstance FindInList(List<CardInstance> list, int instanceId)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].InstanceId == instanceId)
                {
                    return list[i];
                }
            }

            return null;
        }

        private static List<CardInstance> CloneList(List<CardInstance> source)
        {
            var copy = new List<CardInstance>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                copy.Add(source[i].DeepClone());
            }

            return copy;
        }
    }
}
