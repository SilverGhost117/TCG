using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Aethercrown.Unity.Economy
{
    /// <summary>
    /// Account-bound collection, currency, shared pity counter, and receipt ledger state.
    /// Per Docs/PACK_ECONOMY.md §1 &amp; §6: pity counters, Dust, and cards live on the game account
    /// and are shared identically across Gold, bundles, Steam, and Google Play channels.
    /// </summary>
    public sealed class PlayerCollectionState
    {
        private readonly Dictionary<string, int> _ownedCardCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _ownedCosmeticIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _claimedOneTimeSkus = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _grantedReceiptKeys = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Gets the unique account identifier.</summary>
        public string AccountId { get; }

        /// <summary>Gets the earned Gold balance.</summary>
        public int GoldBalance { get; internal set; }

        /// <summary>Gets the account-bound Dust balance (never purchasable directly, never tradable).</summary>
        public int DustBalance { get; internal set; }

        /// <summary>Gets the number of unopened card packs available to open.</summary>
        public int UnopenedPackCount { get; internal set; }

        /// <summary>Gets consecutive packs opened without a natural or pity Epic/Legendary (0..9).</summary>
        public int PacksSinceLastEpic { get; internal set; }

        /// <summary>Gets consecutive packs opened without a natural or pity Legendary (0..29).</summary>
        public int PacksSinceLastLegendary { get; internal set; }

        /// <summary>Gets total lifetime packs opened on this account.</summary>
        public int TotalPacksOpened { get; internal set; }

        /// <summary>Gets a read-only view of owned copy counts by CardId.</summary>
        public IReadOnlyDictionary<string, int> OwnedCardCounts { get; }

        /// <summary>Initializes a new <see cref="PlayerCollectionState"/>.</summary>
        public PlayerCollectionState(
            string accountId,
            int initialGold = 0,
            int initialDust = 0,
            int initialUnopenedPacks = 0)
        {
            if (string.IsNullOrWhiteSpace(accountId))
            {
                throw new ArgumentException("AccountId cannot be null or whitespace.", nameof(accountId));
            }

            AccountId = accountId.Trim();
            GoldBalance = initialGold < 0 ? 0 : initialGold;
            DustBalance = initialDust < 0 ? 0 : initialDust;
            UnopenedPackCount = initialUnopenedPacks < 0 ? 0 : initialUnopenedPacks;
            OwnedCardCounts = new ReadOnlyDictionary<string, int>(_ownedCardCounts);
        }

        /// <summary>Gets the number of owned copies of <paramref name="cardId"/> (0 if unowned).</summary>
        public int GetOwnedCount(string cardId)
        {
            if (string.IsNullOrWhiteSpace(cardId))
            {
                return 0;
            }

            return _ownedCardCounts.TryGetValue(cardId, out int count) ? count : 0;
        }

        /// <summary>Returns true if the account owns the specified cosmetic ID.</summary>
        public bool OwnsCosmetic(string cosmeticId)
        {
            return !string.IsNullOrWhiteSpace(cosmeticId) && _ownedCosmeticIds.Contains(cosmeticId);
        }

        /// <summary>Returns true if a once-per-account SKU has already been claimed on this account.</summary>
        public bool HasClaimedOneTimeSku(string internalSku)
        {
            return !string.IsNullOrWhiteSpace(internalSku) && _claimedOneTimeSkus.Contains(internalSku);
        }

        /// <summary>Returns true if an entitlement receipt idempotency key has already been granted.</summary>
        public bool HasGrantedReceipt(string idempotencyKey)
        {
            return !string.IsNullOrWhiteSpace(idempotencyKey) && _grantedReceiptKeys.Contains(idempotencyKey);
        }

        /// <summary>Grants unopened packs to this account (from quest rewards, ranked rewards, or verified purchases).</summary>
        public void GrantUnopenedPacks(int count)
        {
            if (count < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count), "Pack grant count cannot be negative.");
            }

            UnopenedPackCount += count;
        }

        /// <summary>Grants earned Gold to this account (quests, first win of the day, win rewards).</summary>
        public void GrantGold(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), "Gold grant amount cannot be negative.");
            }

            GoldBalance += amount;
        }

        /// <summary>Grants Dust to this account (ranked/season rewards or disenchanting).</summary>
        public void GrantDust(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), "Dust grant amount cannot be negative.");
            }

            DustBalance += amount;
        }

        /// <summary>Sets account pity counters explicitly (e.g., when loading persisted server account state).</summary>
        public void RestorePityCounters(int packsSinceLastEpic, int packsSinceLastLegendary)
        {
            if (packsSinceLastEpic < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(packsSinceLastEpic), "Pity counter cannot be negative.");
            }

            if (packsSinceLastLegendary < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(packsSinceLastLegendary), "Pity counter cannot be negative.");
            }

            PacksSinceLastEpic = packsSinceLastEpic;
            PacksSinceLastLegendary = packsSinceLastLegendary;
        }

        internal void SetOwnedCount(string cardId, int count)
        {
            if (count <= 0)
            {
                _ownedCardCounts.Remove(cardId);
            }
            else
            {
                _ownedCardCounts[cardId] = count;
            }
        }

        internal void AddCosmetic(string cosmeticId)
        {
            if (!string.IsNullOrWhiteSpace(cosmeticId))
            {
                _ownedCosmeticIds.Add(cosmeticId.Trim());
            }
        }

        internal void RemoveCosmetic(string cosmeticId)
        {
            if (!string.IsNullOrWhiteSpace(cosmeticId))
            {
                _ownedCosmeticIds.Remove(cosmeticId.Trim());
            }
        }

        internal void MarkOneTimeSkuClaimed(string internalSku)
        {
            if (!string.IsNullOrWhiteSpace(internalSku))
            {
                _claimedOneTimeSkus.Add(internalSku.Trim());
            }
        }

        internal void RecordGrantedReceipt(string idempotencyKey)
        {
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                _grantedReceiptKeys.Add(idempotencyKey);
            }
        }

        internal int RevokeUnopenedPacksUpTo(int requestedCount)
        {
            if (requestedCount <= 0)
            {
                return 0;
            }

            int revoked = requestedCount > UnopenedPackCount ? UnopenedPackCount : requestedCount;
            UnopenedPackCount -= revoked;
            return revoked;
        }
    }
}
