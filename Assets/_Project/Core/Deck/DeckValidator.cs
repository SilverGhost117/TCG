using System;
using System.Collections.Generic;
using System.Globalization;
using Aethercrown.Core.Cards;

namespace Aethercrown.Core.Deck
{
    /// <summary>
    /// Enforces all deck construction rules from GDD Section 2.1:
    /// exactly 40 cards, 1 Main Faction + Neutral (all 3 Sub-Factions freely mixable),
    /// maximum 3 copies per CardId across all rarities, and zero tokens (IsToken == true).
    /// </summary>
    public static class DeckValidator
    {
        /// <summary>
        /// Returns true if a single <see cref="CardData"/> is legally includable in a deck of <paramref name="mainFaction"/>.
        /// </summary>
        public static bool IsCardLegalForFaction(CardData card, Faction mainFaction)
        {
            if (card == null)
            {
                throw new ArgumentNullException(nameof(card));
            }

            if (!Enum.IsDefined(typeof(Faction), mainFaction) || !FactionRules.IsMainFaction(mainFaction))
            {
                return false;
            }

            if (card.IsToken)
            {
                return false;
            }

            return card.Faction == mainFaction || card.Faction == Faction.Neutral;
        }

        /// <summary>
        /// Validates a deck specified by <paramref name="cardIds"/> against <paramref name="database"/>.
        /// </summary>
        public static DeckValidationResult Validate(
            Faction mainFaction,
            IReadOnlyList<string> cardIds,
            CardDatabase database)
        {
            return Validate(mainFaction, cardIds, database, null);
        }

        /// <summary>
        /// Validates a deck specified by <paramref name="cardIds"/> against <paramref name="database"/>
        /// and an optional seasonal <paramref name="setAllowlist"/>.
        /// </summary>
        public static DeckValidationResult Validate(
            Faction mainFaction,
            IReadOnlyList<string> cardIds,
            CardDatabase database,
            CardSetAllowlist setAllowlist)
        {
            if (cardIds == null)
            {
                throw new ArgumentNullException(nameof(cardIds));
            }

            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            var errors = new List<DeckValidationError>();
            bool mainFactionValid = ValidateMainFaction(mainFaction, errors);
            ValidateDeckSize(cardIds.Count, errors);

            var resolvedCards = new List<CardData>(cardIds.Count);
            var reportedUnknownIds = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < cardIds.Count; i++)
            {
                string cardId = cardIds[i];
                if (string.IsNullOrWhiteSpace(cardId) || !database.TryGetCard(cardId, out CardData card))
                {
                    string displayId = cardId ?? string.Empty;
                    if (reportedUnknownIds.Add(displayId))
                    {
                        errors.Add(new DeckValidationError(
                            DeckValidationErrorCode.UnknownCardId,
                            displayId,
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "CardId '{0}' does not exist in the CardDatabase.",
                                displayId)));
                    }

                    continue;
                }

                resolvedCards.Add(card);
            }

            ValidateResolvedCards(mainFaction, mainFactionValid, resolvedCards, setAllowlist, errors);
            return new DeckValidationResult(errors);
        }

        /// <summary>
        /// Validates a deck specified directly as <see cref="CardData"/> entries.
        /// </summary>
        public static DeckValidationResult Validate(
            Faction mainFaction,
            IReadOnlyList<CardData> cards)
        {
            return Validate(mainFaction, cards, null);
        }

        /// <summary>
        /// Validates a deck specified directly as <see cref="CardData"/> entries against an optional
        /// seasonal <paramref name="setAllowlist"/>.
        /// </summary>
        public static DeckValidationResult Validate(
            Faction mainFaction,
            IReadOnlyList<CardData> cards,
            CardSetAllowlist setAllowlist)
        {
            if (cards == null)
            {
                throw new ArgumentNullException(nameof(cards));
            }

            var errors = new List<DeckValidationError>();
            bool mainFactionValid = ValidateMainFaction(mainFaction, errors);
            ValidateDeckSize(cards.Count, errors);

            var nonNullCards = new List<CardData>(cards.Count);
            bool reportedNull = false;

            for (int i = 0; i < cards.Count; i++)
            {
                CardData card = cards[i];
                if (card == null)
                {
                    if (!reportedNull)
                    {
                        reportedNull = true;
                        errors.Add(new DeckValidationError(
                            DeckValidationErrorCode.UnknownCardId,
                            string.Empty,
                            "Deck contains a null CardData entry."));
                    }

                    continue;
                }

                nonNullCards.Add(card);
            }

            ValidateResolvedCards(mainFaction, mainFactionValid, nonNullCards, setAllowlist, errors);
            return new DeckValidationResult(errors);
        }

        private static bool ValidateMainFaction(Faction mainFaction, List<DeckValidationError> errors)
        {
            if (!Enum.IsDefined(typeof(Faction), mainFaction) || !FactionRules.IsMainFaction(mainFaction))
            {
                errors.Add(new DeckValidationError(
                    DeckValidationErrorCode.InvalidMainFaction,
                    string.Empty,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Deck must choose one of the 5 Sovereign Main Factions; '{0}' is not a valid Main Faction.",
                        mainFaction)));
                return false;
            }

            return true;
        }

        private static void ValidateDeckSize(int count, List<DeckValidationError> errors)
        {
            if (count != DeckRules.RequiredDeckSize)
            {
                errors.Add(new DeckValidationError(
                    DeckValidationErrorCode.InvalidDeckSize,
                    string.Empty,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Deck must contain exactly {0} cards, but contains {1}.",
                        DeckRules.RequiredDeckSize,
                        count)));
            }
        }

        private static void ValidateResolvedCards(
            Faction mainFaction,
            bool mainFactionValid,
            List<CardData> cards,
            CardSetAllowlist setAllowlist,
            List<DeckValidationError> errors)
        {
            var copyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var uniqueOrder = new List<CardData>();

            for (int i = 0; i < cards.Count; i++)
            {
                CardData card = cards[i];
                if (copyCounts.TryGetValue(card.CardId, out int currentCount))
                {
                    copyCounts[card.CardId] = currentCount + 1;
                }
                else
                {
                    copyCounts[card.CardId] = 1;
                    uniqueOrder.Add(card);
                }
            }

            // Iterate in deterministic first-seen order.
            for (int i = 0; i < uniqueOrder.Count; i++)
            {
                CardData card = uniqueOrder[i];
                int copies = copyCounts[card.CardId];

                if (card.IsToken)
                {
                    errors.Add(new DeckValidationError(
                        DeckValidationErrorCode.TokenNotAllowedInDeck,
                        card.CardId,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Token card '{0}' ({1}) cannot be placed in a deck.",
                            card.CardId,
                            card.CardName)));
                }

                if (mainFactionValid && card.Faction != mainFaction && card.Faction != Faction.Neutral)
                {
                    errors.Add(new DeckValidationError(
                        DeckValidationErrorCode.IllegalFaction,
                        card.CardId,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Card '{0}' belongs to Faction '{1}', which is illegal in a '{2}' deck.",
                            card.CardId,
                            card.Faction,
                            mainFaction)));
                }

                if (copies > DeckRules.MaxCopiesPerCard)
                {
                    errors.Add(new DeckValidationError(
                        DeckValidationErrorCode.CopyLimitExceeded,
                        card.CardId,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Card '{0}' ({1}) appears {2} times, exceeding the maximum of {3} copies.",
                            card.CardId,
                            card.Rarity,
                            copies,
                            DeckRules.MaxCopiesPerCard)));
                }

                if (setAllowlist != null && !setAllowlist.IsCardAllowed(card.CardId))
                {
                    errors.Add(new DeckValidationError(
                        DeckValidationErrorCode.CardNotInAllowedSet,
                        card.CardId,
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Card '{0}' is not legal in format '{1}' for season '{2}'.",
                            card.CardId,
                            setAllowlist.FormatId,
                            setAllowlist.SeasonId)));
                }
            }
        }
    }
}
