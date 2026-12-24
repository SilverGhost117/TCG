using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;

namespace Aethercrown.Core.Cards
{
    /// <summary>
    /// Immutable runtime catalog of validated <see cref="CardData"/> definitions indexed by <see cref="CardData.CardId"/>.
    /// </summary>
    public sealed class CardDatabase
    {
        private readonly CardData[] _allCards;
        private readonly Dictionary<string, CardData> _cardsById;

        /// <summary>Gets all cards in deterministic load order.</summary>
        public IReadOnlyList<CardData> AllCards { get; }

        /// <summary>Gets a read-only dictionary mapping CardId to CardData using ordinal string comparison.</summary>
        public IReadOnlyDictionary<string, CardData> CardsById { get; }

        /// <summary>Gets the total number of cards in the database.</summary>
        public int Count => _allCards.Length;

        /// <summary>
        /// Initializes a new immutable <see cref="CardDatabase"/> from a sequence of cards.
        /// Throws if any card is null or shares a duplicate CardId.
        /// </summary>
        public CardDatabase(IEnumerable<CardData> cards)
        {
            if (cards == null)
            {
                throw new ArgumentNullException(nameof(cards));
            }

            var list = new List<CardData>();
            var map = new Dictionary<string, CardData>(StringComparer.Ordinal);
            var seenCaseInsensitive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CardData card in cards)
            {
                if (card == null)
                {
                    throw new ArgumentException("Card collection cannot contain null entries.", nameof(cards));
                }

                if (!seenCaseInsensitive.Add(card.CardId))
                {
                    throw new ArgumentException(
                        string.Format(CultureInfo.InvariantCulture, "Duplicate CardId '{0}' in CardDatabase.", card.CardId),
                        nameof(cards));
                }

                list.Add(card);
                map.Add(card.CardId, card);
            }

            _allCards = list.Count == 0 ? Array.Empty<CardData>() : list.ToArray();
            _cardsById = map;
            AllCards = Array.AsReadOnly(_allCards);
            CardsById = new ReadOnlyDictionary<string, CardData>(_cardsById);
        }

        /// <summary>
        /// Returns true if a card with the specified <paramref name="cardId"/> exists.
        /// </summary>
        public bool Contains(string cardId)
        {
            return !string.IsNullOrEmpty(cardId) && _cardsById.ContainsKey(cardId);
        }

        /// <summary>
        /// Attempts to look up a card by its exact <paramref name="cardId"/>.
        /// </summary>
        public bool TryGetCard(string cardId, out CardData card)
        {
            if (string.IsNullOrEmpty(cardId))
            {
                card = null;
                return false;
            }

            return _cardsById.TryGetValue(cardId, out card);
        }

        /// <summary>
        /// Retrieves a card by its exact <paramref name="cardId"/> or throws <see cref="KeyNotFoundException"/>.
        /// </summary>
        public CardData GetCard(string cardId)
        {
            if (!TryGetCard(cardId, out CardData card))
            {
                throw new KeyNotFoundException(
                    string.Format(CultureInfo.InvariantCulture, "CardId '{0}' was not found in CardDatabase.", cardId ?? "<null>"));
            }

            return card;
        }

        /// <summary>
        /// Returns all collectible (non-token) cards in deterministic order.
        /// </summary>
        public IReadOnlyList<CardData> GetCollectibleCards()
        {
            var result = new List<CardData>();
            for (int i = 0; i < _allCards.Length; i++)
            {
                if (!_allCards[i].IsToken)
                {
                    result.Add(_allCards[i]);
                }
            }

            return result.AsReadOnly();
        }

        /// <summary>
        /// Returns all token cards (IsToken == true) in deterministic order.
        /// </summary>
        public IReadOnlyList<CardData> GetTokens()
        {
            var result = new List<CardData>();
            for (int i = 0; i < _allCards.Length; i++)
            {
                if (_allCards[i].IsToken)
                {
                    result.Add(_allCards[i]);
                }
            }

            return result.AsReadOnly();
        }

        /// <summary>
        /// Returns all cards belonging to a given faction in deterministic order.
        /// </summary>
        public IReadOnlyList<CardData> GetByFaction(Faction faction, bool includeTokens = false)
        {
            var result = new List<CardData>();
            for (int i = 0; i < _allCards.Length; i++)
            {
                CardData card = _allCards[i];
                if (card.Faction == faction && (includeTokens || !card.IsToken))
                {
                    result.Add(card);
                }
            }

            return result.AsReadOnly();
        }
    }
}
