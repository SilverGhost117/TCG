using System;
using System.Collections.Generic;
using Aethercrown.Core.Cards;
using Aethercrown.Core.Deck;

namespace Aethercrown.Unity.Economy
{
    /// <summary>
    /// Immutable record for a single card pulled from a 5-card pack.
    /// </summary>
    public sealed class PackCardPull
    {
        /// <summary>Gets the 0-based slot index (0..3 = standard slots, 4 = guaranteed Rare+ slot).</summary>
        public int SlotIndex { get; }

        /// <summary>Gets the pulled collectible <see cref="CardData"/>.</summary>
        public CardData Card { get; }

        /// <summary>Gets whether this pull added the player's very first copy of this CardId.</summary>
        public bool IsNewCard { get; }

        /// <summary>Gets the player's owned count of this CardId after applying this pull (capped at 3).</summary>
        public int NewOwnedCount { get; }

        /// <summary>Gets whether this pull exceeded the 3-copy playset and was auto-disenchanted into Dust.</summary>
        public bool AutoDisenchanted { get; }

        /// <summary>Gets the Dust awarded by auto-disenchant (0 if kept in collection).</summary>
        public int DustGranted { get; }

        /// <summary>Gets whether this slot was upgraded to Epic by the 10-pack Epic pity timer.</summary>
        public bool UpgradedByEpicPity { get; }

        /// <summary>Gets whether this slot was upgraded to Legendary by the 30-pack Legendary pity timer.</summary>
        public bool UpgradedByLegendaryPity { get; }

        public PackCardPull(
            int slotIndex,
            CardData card,
            bool isNewCard,
            int newOwnedCount,
            bool autoDisenchanted,
            int dustGranted,
            bool upgradedByEpicPity,
            bool upgradedByLegendaryPity)
        {
            SlotIndex = slotIndex;
            Card = card ?? throw new ArgumentNullException(nameof(card));
            IsNewCard = isNewCard;
            NewOwnedCount = newOwnedCount;
            AutoDisenchanted = autoDisenchanted;
            DustGranted = dustGranted;
            UpgradedByEpicPity = upgradedByEpicPity;
            UpgradedByLegendaryPity = upgradedByLegendaryPity;
        }
    }

    /// <summary>
    /// Immutable outcome of opening a single 5-card pack via <see cref="PackOpeningService"/>.
    /// </summary>
    public sealed class PackOpeningResult
    {
        private readonly PackCardPull[] _pulls;

        public bool IsSuccess { get; }
        public string ErrorReason { get; }
        public ulong PackSeed { get; }
        public IReadOnlyList<PackCardPull> Pulls { get; }
        public int TotalDustGranted { get; }
        public bool EpicPityTriggered { get; }
        public bool LegendaryPityTriggered { get; }
        public int PacksSinceLastEpicAfter { get; }
        public int PacksSinceLastLegendaryAfter { get; }

        private PackOpeningResult(
            bool isSuccess,
            string errorReason,
            ulong packSeed,
            PackCardPull[] pulls,
            int totalDustGranted,
            bool epicPityTriggered,
            bool legendaryPityTriggered,
            int packsSinceLastEpicAfter,
            int packsSinceLastLegendaryAfter)
        {
            IsSuccess = isSuccess;
            ErrorReason = errorReason ?? string.Empty;
            PackSeed = packSeed;
            _pulls = pulls ?? Array.Empty<PackCardPull>();
            Pulls = Array.AsReadOnly(_pulls);
            TotalDustGranted = totalDustGranted;
            EpicPityTriggered = epicPityTriggered;
            LegendaryPityTriggered = legendaryPityTriggered;
            PacksSinceLastEpicAfter = packsSinceLastEpicAfter;
            PacksSinceLastLegendaryAfter = packsSinceLastLegendaryAfter;
        }

        public static PackOpeningResult Succeeded(
            ulong packSeed,
            PackCardPull[] pulls,
            int totalDustGranted,
            bool epicPityTriggered,
            bool legendaryPityTriggered,
            int packsSinceLastEpicAfter,
            int packsSinceLastLegendaryAfter)
        {
            return new PackOpeningResult(
                true,
                string.Empty,
                packSeed,
                pulls,
                totalDustGranted,
                epicPityTriggered,
                legendaryPityTriggered,
                packsSinceLastEpicAfter,
                packsSinceLastLegendaryAfter);
        }

        public static PackOpeningResult Failed(string errorReason)
        {
            return new PackOpeningResult(false, errorReason, 0UL, Array.Empty<PackCardPull>(), 0, false, false, 0, 0);
        }
    }

    /// <summary>
    /// Immutable outcome of crafting a card by CardId.
    /// </summary>
    public sealed class CraftCardResult
    {
        public bool IsSuccess { get; }
        public string ErrorReason { get; }
        public string CardId { get; }
        public int DustSpent { get; }
        public int NewOwnedCount { get; }
        public int RemainingDust { get; }

        public CraftCardResult(bool isSuccess, string errorReason, string cardId, int dustSpent, int newOwnedCount, int remainingDust)
        {
            IsSuccess = isSuccess;
            ErrorReason = errorReason ?? string.Empty;
            CardId = cardId ?? string.Empty;
            DustSpent = dustSpent;
            NewOwnedCount = newOwnedCount;
            RemainingDust = remainingDust;
        }
    }

    /// <summary>
    /// Immutable outcome of manually disenchanting owned copies into Dust.
    /// </summary>
    public sealed class DisenchantCardResult
    {
        public bool IsSuccess { get; }
        public string ErrorReason { get; }
        public string CardId { get; }
        public int CopiesDisenchanted { get; }
        public int DustGained { get; }
        public int RemainingOwnedCount { get; }
        public int TotalDust { get; }

        public DisenchantCardResult(
            bool isSuccess,
            string errorReason,
            string cardId,
            int copiesDisenchanted,
            int dustGained,
            int remainingOwnedCount,
            int totalDust)
        {
            IsSuccess = isSuccess;
            ErrorReason = errorReason ?? string.Empty;
            CardId = cardId ?? string.Empty;
            CopiesDisenchanted = copiesDisenchanted;
            DustGained = dustGained;
            RemainingOwnedCount = remainingOwnedCount;
            TotalDust = totalDust;
        }
    }

    /// <summary>
    /// Combined deck validation outcome enforcing both <see cref="DeckValidator"/> rules and account card ownership.
    /// </summary>
    public sealed class OwnedDeckValidationResult
    {
        private readonly string[] _missingOwnedCardIds;

        /// <summary>Gets the underlying Core <see cref="DeckValidationResult"/>.</summary>
        public DeckValidationResult DeckRulesResult { get; }

        /// <summary>Gets the CardIds where the deck requests more copies than the account currently owns.</summary>
        public IReadOnlyList<string> MissingOwnedCardIds { get; }

        /// <summary>Gets whether the deck satisfies all DeckValidator rules AND the account owns every copy.</summary>
        public bool IsPlayable => DeckRulesResult.IsValid && _missingOwnedCardIds.Length == 0;

        public OwnedDeckValidationResult(DeckValidationResult deckRulesResult, IReadOnlyList<string> missingOwnedCardIds)
        {
            DeckRulesResult = deckRulesResult ?? throw new ArgumentNullException(nameof(deckRulesResult));
            if (missingOwnedCardIds == null || missingOwnedCardIds.Count == 0)
            {
                _missingOwnedCardIds = Array.Empty<string>();
            }
            else
            {
                _missingOwnedCardIds = new string[missingOwnedCardIds.Count];
                for (int i = 0; i < missingOwnedCardIds.Count; i++)
                {
                    _missingOwnedCardIds[i] = missingOwnedCardIds[i];
                }
            }

            MissingOwnedCardIds = Array.AsReadOnly(_missingOwnedCardIds);
        }
    }
}
