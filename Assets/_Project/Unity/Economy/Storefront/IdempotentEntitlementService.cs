using System;
using System.Collections.Generic;

namespace Aethercrown.Unity.Economy.Storefront
{
    /// <summary>
    /// Outcome status of verifying a <see cref="PurchaseReceipt"/> through <see cref="IEntitlementVerifier"/>.
    /// </summary>
    public enum EntitlementVerificationStatus
    {
        /// <summary>Receipt verified and entitlements newly granted to the account.</summary>
        Granted = 0,

        /// <summary>Receipt idempotency key was already processed; zero duplicate goods granted.</summary>
        DuplicateAlreadyGranted = 1,

        /// <summary>Receipt was null, missing TransactionId/PurchaseToken, or not in a grantable status.</summary>
        RejectedInvalidReceipt = 2,

        /// <summary>Store ProductId could not be mapped to any catalog SKU.</summary>
        RejectedUnknownProduct = 3,

        /// <summary>Account already claimed this once-per-account SKU.</summary>
        RejectedOneTimeLimitReached = 4,

        /// <summary>Server/platform signature or purchase-token validation hook rejected the receipt.</summary>
        RejectedPlatformVerificationFailed = 5,

        /// <summary>Refund processed and remaining unopened packs revoked safely (never negative).</summary>
        RefundRevoked = 6
    }

    /// <summary>
    /// Optional server/platform receipt validation hook (e.g., Steam FinalizeTxn or Google Play Developer API).
    /// </summary>
    public interface IPlatformReceiptValidator
    {
        /// <summary>Validates authenticity of <paramref name="receipt"/> against the platform backend.</summary>
        bool ValidateReceipt(PurchaseReceipt receipt, out string failureReason);
    }

    /// <summary>
    /// Immutable outcome returned by <see cref="IEntitlementVerifier"/>.
    /// </summary>
    public sealed class EntitlementVerificationResult
    {
        private readonly string[] _cosmeticsGranted;

        public EntitlementVerificationStatus Status { get; }
        public string Reason { get; }
        public PurchaseReceipt Receipt { get; }
        public string InternalSku { get; }
        public int PacksGranted { get; }
        public int PacksRevoked { get; }
        public IReadOnlyList<string> CosmeticsGranted { get; }

        /// <summary>
        /// Gets whether the storefront should acknowledge this purchase (true for both fresh Grants
        /// and DuplicateAlreadyGranted retries so Google Play does not auto-refund an already fulfilled order).
        /// </summary>
        public bool ShouldAcknowledgePurchase =>
            Status == EntitlementVerificationStatus.Granted
            || Status == EntitlementVerificationStatus.DuplicateAlreadyGranted;

        public EntitlementVerificationResult(
            EntitlementVerificationStatus status,
            string reason,
            PurchaseReceipt receipt,
            string internalSku,
            int packsGranted,
            IReadOnlyList<string> cosmeticsGranted,
            int packsRevoked = 0)
        {
            Status = status;
            Reason = reason ?? string.Empty;
            Receipt = receipt;
            InternalSku = internalSku ?? string.Empty;
            PacksGranted = packsGranted;
            PacksRevoked = packsRevoked;

            if (cosmeticsGranted == null || cosmeticsGranted.Count == 0)
            {
                _cosmeticsGranted = Array.Empty<string>();
            }
            else
            {
                _cosmeticsGranted = new string[cosmeticsGranted.Count];
                for (int i = 0; i < cosmeticsGranted.Count; i++)
                {
                    _cosmeticsGranted[i] = cosmeticsGranted[i];
                }
            }

            CosmeticsGranted = Array.AsReadOnly(_cosmeticsGranted);
        }
    }

    /// <summary>
    /// Idempotent server/entitlement verification interface guaranteeing duplicate or retried
    /// <see cref="PurchaseReceipt"/> payloads can never double-grant packs or cosmetics.
    /// </summary>
    public interface IEntitlementVerifier
    {
        /// <summary>Verifies <paramref name="receipt"/> and idempotently grants entitlements to <paramref name="account"/>.</summary>
        EntitlementVerificationResult VerifyAndGrant(PlayerCollectionState account, PurchaseReceipt receipt);

        /// <summary>Processes a refunded/charged-back receipt per Docs/PACK_ECONOMY.md §6 rule 6.</summary>
        EntitlementVerificationResult ProcessRefund(PlayerCollectionState account, PurchaseReceipt refundReceipt);

        /// <summary>Returns true if the receipt's idempotency key has already been granted.</summary>
        bool HasProcessedReceipt(string idempotencyKey);
    }

    /// <summary>
    /// Reference idempotent entitlement verification service backed by <see cref="StoreProductCatalog"/>
    /// and an explicit processed-receipt ledger.
    /// </summary>
    public sealed class IdempotentEntitlementService : IEntitlementVerifier
    {
        private readonly StoreProductCatalog _catalog;
        private readonly IPlatformReceiptValidator _platformValidator;
        private readonly HashSet<string> _processedReceiptKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _refundedReceiptKeys = new HashSet<string>(StringComparer.Ordinal);

        public IdempotentEntitlementService(
            StoreProductCatalog catalog,
            IPlatformReceiptValidator platformValidator = null)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _platformValidator = platformValidator;
        }

        /// <inheritdoc />
        public bool HasProcessedReceipt(string idempotencyKey)
        {
            return !string.IsNullOrWhiteSpace(idempotencyKey) && _processedReceiptKeys.Contains(idempotencyKey);
        }

        /// <inheritdoc />
        public EntitlementVerificationResult VerifyAndGrant(PlayerCollectionState account, PurchaseReceipt receipt)
        {
            if (account == null)
            {
                throw new ArgumentNullException(nameof(account));
            }

            if (receipt == null || string.IsNullOrEmpty(receipt.IdempotencyKey))
            {
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.RejectedInvalidReceipt,
                    "Receipt is null or missing TransactionId/PurchaseToken.",
                    receipt,
                    string.Empty,
                    0,
                    Array.Empty<string>());
            }

            if (receipt.Status != PurchaseReceiptStatus.Purchased
                && receipt.Status != PurchaseReceiptStatus.Verified
                && receipt.Status != PurchaseReceiptStatus.Acknowledged)
            {
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.RejectedInvalidReceipt,
                    "Receipt status '" + receipt.Status + "' is not eligible for fulfillment.",
                    receipt,
                    receipt.InternalSku,
                    0,
                    Array.Empty<string>());
            }

            if (!string.IsNullOrEmpty(receipt.AccountId)
                && !string.Equals(receipt.AccountId, account.AccountId, StringComparison.Ordinal))
            {
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.RejectedInvalidReceipt,
                    "Receipt AccountId does not match target PlayerCollectionState.",
                    receipt,
                    receipt.InternalSku,
                    0,
                    Array.Empty<string>());
            }

            if (!ResolveProduct(receipt, out StoreProductDefinition product))
            {
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.RejectedUnknownProduct,
                    "Unknown store ProductId '" + receipt.ProductId + "' on platform " + receipt.Platform + ".",
                    receipt,
                    receipt.InternalSku,
                    0,
                    Array.Empty<string>());
            }

            // Idempotency guard: duplicate or retried receipt NEVER double-grants!
            if (_processedReceiptKeys.Contains(receipt.IdempotencyKey) || account.HasGrantedReceipt(receipt.IdempotencyKey))
            {
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.DuplicateAlreadyGranted,
                    "Receipt '" + receipt.IdempotencyKey + "' was already granted; skipping duplicate fulfillment.",
                    receipt.WithStatus(PurchaseReceiptStatus.Verified),
                    product.InternalSku,
                    0,
                    Array.Empty<string>());
            }

            if (_platformValidator != null && !_platformValidator.ValidateReceipt(receipt, out string validationFailure))
            {
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.RejectedPlatformVerificationFailed,
                    string.IsNullOrEmpty(validationFailure) ? "Platform receipt verification failed." : validationFailure,
                    receipt,
                    product.InternalSku,
                    0,
                    Array.Empty<string>());
            }

            if (product.IsOneTimePerAccount && account.HasClaimedOneTimeSku(product.InternalSku))
            {
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.RejectedOneTimeLimitReached,
                    "One-time SKU '" + product.InternalSku + "' has already been claimed on this account.",
                    receipt,
                    product.InternalSku,
                    0,
                    Array.Empty<string>());
            }

            // Record idempotency key & grant entitlements atomically.
            _processedReceiptKeys.Add(receipt.IdempotencyKey);
            account.RecordGrantedReceipt(receipt.IdempotencyKey);

            if (product.PackCount > 0)
            {
                account.GrantUnopenedPacks(product.PackCount);
            }

            for (int i = 0; i < product.CosmeticIds.Count; i++)
            {
                account.AddCosmetic(product.CosmeticIds[i]);
            }

            if (product.IsOneTimePerAccount)
            {
                account.MarkOneTimeSkuClaimed(product.InternalSku);
            }

            return new EntitlementVerificationResult(
                EntitlementVerificationStatus.Granted,
                string.Empty,
                receipt.WithStatus(PurchaseReceiptStatus.Verified),
                product.InternalSku,
                product.PackCount,
                product.CosmeticIds);
        }

        /// <inheritdoc />
        public EntitlementVerificationResult ProcessRefund(PlayerCollectionState account, PurchaseReceipt refundReceipt)
        {
            if (account == null)
            {
                throw new ArgumentNullException(nameof(account));
            }

            if (refundReceipt == null || string.IsNullOrEmpty(refundReceipt.IdempotencyKey))
            {
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.RejectedInvalidReceipt,
                    "Refund receipt is invalid.",
                    refundReceipt,
                    string.Empty,
                    0,
                    Array.Empty<string>());
            }

            if (_refundedReceiptKeys.Contains(refundReceipt.IdempotencyKey))
            {
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.DuplicateAlreadyGranted,
                    "Refund already processed for '" + refundReceipt.IdempotencyKey + "'.",
                    refundReceipt.WithStatus(PurchaseReceiptStatus.Refunded),
                    refundReceipt.InternalSku,
                    0,
                    Array.Empty<string>());
            }

            if (!ResolveProduct(refundReceipt, out StoreProductDefinition product))
            {
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.RejectedUnknownProduct,
                    "Unknown store ProductId for refund.",
                    refundReceipt,
                    refundReceipt.InternalSku,
                    0,
                    Array.Empty<string>());
            }

            _refundedReceiptKeys.Add(refundReceipt.IdempotencyKey);

            // Per Docs/PACK_ECONOMY.md §6 rule 6: revoke unopened packs first; never drop below 0.
            int revokedPacks = account.RevokeUnopenedPacksUpTo(product.PackCount);
            for (int i = 0; i < product.CosmeticIds.Count; i++)
            {
                account.RemoveCosmetic(product.CosmeticIds[i]);
            }

            return new EntitlementVerificationResult(
                EntitlementVerificationStatus.RefundRevoked,
                "Revoked " + revokedPacks + " unopened pack(s) for refunded order.",
                refundReceipt.WithStatus(PurchaseReceiptStatus.Refunded),
                product.InternalSku,
                0,
                Array.Empty<string>(),
                revokedPacks);
        }

        private bool ResolveProduct(PurchaseReceipt receipt, out StoreProductDefinition product)
        {
            if (!string.IsNullOrEmpty(receipt.ProductId)
                && _catalog.TryResolveByStoreProductId(receipt.Platform, receipt.ProductId, out product))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(receipt.InternalSku)
                && _catalog.TryGetByInternalSku(receipt.InternalSku, out product))
            {
                return true;
            }

            product = null;
            return false;
        }
    }
}
