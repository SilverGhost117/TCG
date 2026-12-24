using System;

namespace Aethercrown.Unity.Economy.Storefront
{
    /// <summary>
    /// Lifecycle state of a cross-platform <see cref="PurchaseReceipt"/>.
    /// </summary>
    public enum PurchaseReceiptStatus
    {
        Pending = 0,
        Purchased = 1,
        Verified = 2,
        Acknowledged = 3,
        Failed = 4,
        Cancelled = 5,
        Refunded = 6
    }

    /// <summary>
    /// Common platform-agnostic receipt model emitted by Steam, Google Play, and LocalMock storefronts
    /// and routed through <see cref="IEntitlementVerifier"/> for idempotent fulfillment.
    /// </summary>
    public sealed class PurchaseReceipt
    {
        /// <summary>Gets the originating storefront platform.</summary>
        public StorefrontPlatform Platform { get; }

        /// <summary>Gets the store transaction/order ID (Steam orderid/transid, Google orderId, or Mock tx ID).</summary>
        public string TransactionId { get; }

        /// <summary>Gets the store purchase token (Google Play purchaseToken; mirrors TransactionId on Steam/Mock).</summary>
        public string PurchaseToken { get; }

        /// <summary>Gets the store-specific product ID returned by the platform SDK.</summary>
        public string ProductId { get; }

        /// <summary>Gets the optional canonical internal SKU resolved from the catalog.</summary>
        public string InternalSku { get; }

        /// <summary>Gets the target Aethercrown account identifier.</summary>
        public string AccountId { get; }

        /// <summary>Gets the current receipt status.</summary>
        public PurchaseReceiptStatus Status { get; }

        /// <summary>Gets the optional raw platform verification payload/signature.</summary>
        public string RawPayload { get; }

        /// <summary>
        /// Gets the canonical idempotency key (&lt;Platform&gt;:&lt;PurchaseToken or TransactionId&gt;) used to
        /// prevent duplicate or retried receipts from double-granting entitlements.
        /// </summary>
        public string IdempotencyKey { get; }

        public PurchaseReceipt(
            StorefrontPlatform platform,
            string transactionId,
            string purchaseToken,
            string productId,
            string internalSku,
            string accountId,
            PurchaseReceiptStatus status,
            string rawPayload = "")
        {
            Platform = platform;
            TransactionId = (transactionId ?? string.Empty).Trim();
            PurchaseToken = (purchaseToken ?? string.Empty).Trim();
            ProductId = (productId ?? string.Empty).Trim();
            InternalSku = (internalSku ?? string.Empty).Trim();
            AccountId = (accountId ?? string.Empty).Trim();
            Status = status;
            RawPayload = rawPayload ?? string.Empty;

            string tokenOrTx = !string.IsNullOrEmpty(PurchaseToken) ? PurchaseToken : TransactionId;
            IdempotencyKey = string.IsNullOrEmpty(tokenOrTx)
                ? string.Empty
                : platform + ":" + tokenOrTx;
        }

        /// <summary>Returns a copy of this receipt transitioned to <paramref name="newStatus"/>.</summary>
        public PurchaseReceipt WithStatus(PurchaseReceiptStatus newStatus)
        {
            return new PurchaseReceipt(
                Platform,
                TransactionId,
                PurchaseToken,
                ProductId,
                InternalSku,
                AccountId,
                newStatus,
                RawPayload);
        }
    }
}
