using System;
using System.Collections.Generic;

namespace Aethercrown.Core.Deck
{
    /// <summary>
    /// Immutable set-rotation allowlist (plus optional banlist) enforced by <see cref="DeckValidator"/>
    /// for seasonal Standard Ranked and Casual formats.
    /// </summary>
    public sealed class CardSetAllowlist
    {
        private readonly HashSet<string> _allowedCardIds;
        private readonly HashSet<string> _bannedCardIds;

        /// <summary>Gets the format identifier (e.g. "Standard", "Unlimited").</summary>
        public string FormatId { get; }

        /// <summary>Gets the active SeasonId this rotation belongs to (e.g. "2026-S1").</summary>
        public string SeasonId { get; }

        /// <summary>Gets whether an empty allowlist permits all non-banned collectible cards (Unlimited mode).</summary>
        public bool AllowAllWhenEmpty { get; }

        /// <summary>Gets the count of explicitly allowlisted CardIds.</summary>
        public int AllowedCount => _allowedCardIds.Count;

        /// <summary>Gets the count of explicitly banned CardIds.</summary>
        public int BannedCount => _bannedCardIds.Count;

        private CardSetAllowlist(
            string formatId,
            string seasonId,
            HashSet<string> allowedCardIds,
            HashSet<string> bannedCardIds,
            bool allowAllWhenEmpty)
        {
            if (string.IsNullOrWhiteSpace(formatId))
            {
                throw new ArgumentException("FormatId cannot be null or whitespace.", nameof(formatId));
            }

            if (string.IsNullOrWhiteSpace(seasonId))
            {
                throw new ArgumentException("SeasonId cannot be null or whitespace.", nameof(seasonId));
            }

            FormatId = formatId.Trim();
            SeasonId = seasonId.Trim();
            _allowedCardIds = allowedCardIds;
            _bannedCardIds = bannedCardIds;
            AllowAllWhenEmpty = allowAllWhenEmpty;
        }

        /// <summary>
        /// Creates a strict rotation allowlist permitting only cards present in <paramref name="allowedCardIds"/>
        /// and absent from <paramref name="bannedCardIds"/>.
        /// </summary>
        public static CardSetAllowlist CreateStrict(
            string formatId,
            string seasonId,
            IEnumerable<string> allowedCardIds,
            IEnumerable<string> bannedCardIds = null)
        {
            if (allowedCardIds == null)
            {
                throw new ArgumentNullException(nameof(allowedCardIds));
            }

            var allowed = CopyIds(allowedCardIds);
            var banned = bannedCardIds != null
                ? CopyIds(bannedCardIds)
                : new HashSet<string>(StringComparer.Ordinal);

            return new CardSetAllowlist(formatId, seasonId, allowed, banned, allowAllWhenEmpty: false);
        }

        /// <summary>
        /// Creates an Unlimited/Practice allowlist permitting all collectible cards except optional bans.
        /// </summary>
        public static CardSetAllowlist CreateUnlimited(
            string seasonId,
            IEnumerable<string> bannedCardIds = null)
        {
            var banned = bannedCardIds != null
                ? CopyIds(bannedCardIds)
                : new HashSet<string>(StringComparer.Ordinal);

            return new CardSetAllowlist(
                "Unlimited",
                seasonId,
                new HashSet<string>(StringComparer.Ordinal),
                banned,
                allowAllWhenEmpty: true);
        }

        /// <summary>
        /// Returns true if <paramref name="cardId"/> is legal under this set-rotation allowlist.
        /// </summary>
        public bool IsCardAllowed(string cardId)
        {
            if (string.IsNullOrWhiteSpace(cardId))
            {
                return false;
            }

            if (_bannedCardIds.Contains(cardId))
            {
                return false;
            }

            if (_allowedCardIds.Count > 0)
            {
                return _allowedCardIds.Contains(cardId);
            }

            return AllowAllWhenEmpty;
        }

        private static HashSet<string> CopyIds(IEnumerable<string> source)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in source)
            {
                if (!string.IsNullOrWhiteSpace(id))
                {
                    set.Add(id.Trim());
                }
            }

            return set;
        }
    }
}
