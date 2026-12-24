using System;
using System.Collections.Generic;
using System.Globalization;

namespace Aethercrown.Unity.Economy.Storefront
{
    /// <summary>
    /// Deterministic local/Editor mock storefront provider for rapid UI iteration and NUnit tests.
    /// Supports instant purchase simulation, duplicate/retried receipt replay, forced failures, and refunds.
    /// </summary>
    public sealed class LocalMockStorefrontProvider : IStorefrontProvider
    {
        private readonly HashSet<string> _acknowledgedKeys = new HashSet<string>(StringComparer.Ordinal);
        private StoreProductCatalog _catalog;
        private IEntitlementVerifier _verifier;
        private PlayerCollectionState _account;
        private int _nextTxSequence;

        /// <inheritdoc />
        public StorefrontPlatform Platform => StorefrontPlatform.LocalMock;

        /// <inheritdoc />
        public bool IsInitialized { get; private set; }

        /// <inheritdoc />
        public StoreComplianceMetadata ComplianceMetadata { get; }

        /// <summary>Gets or sets whether the next <see cref="InitiatePurchase"/> call simulates a store failure.</summary>
        public bool SimulateNextPurchaseFailure { get; set; }

        /// <summary>Gets total purchase attempts issued through this mock provider.</summary>
        public int PurchaseAttemptCount { get; private set; }

        /// <summary>Gets total unique receipts acknowledged by this mock provider.</summary>
        public int AcknowledgedCount => _acknowledgedKeys.Count;

        /// <summary>Gets the most recent <see cref="EntitlementVerificationResult"/> processed.</summary>
        public EntitlementVerificationResult LastVerificationResult { get; private set; }

        /// <inheritdoc />
        public event Action<EntitlementVerificationResult> OnEntitlementResolved;

        /// <inheritdoc />
        public event Action<string, string> OnPurchaseFailed;

        public LocalMockStorefrontProvider()
        {
            ComplianceMetadata = new StoreComplianceMetadata(
                requiresRandomizedOddsDisclosure: true,
                requiresAiArtDisclosure: true,
                usesPreGeneratedAi2DArt: true,
                usesLiveRuntimeAiGeneration: false,
                supportsMarketplaceTrading: false,
                aiArtDisclosureStatement: SteamStorefrontProvider.DefaultSteamAi2DArtDisclosure);
        }

        /// <inheritdoc />
        public void Initialize(
            StoreProductCatalog catalog,
            IEntitlementVerifier entitlementVerifier,
            PlayerCollectionState account)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _verifier = entitlementVerifier ?? throw new ArgumentNullException(nameof(entitlementVerifier));
            _account = account ?? throw new ArgumentNullException(nameof(account));
            IsInitialized = true;
        }

        /// <inheritdoc />
        public bool TryGetStoreProductId(string internalSku, out string storeProductId)
        {
            if (_catalog == null)
            {
                storeProductId = null;
                return false;
            }

            return _catalog.TryGetStoreProductId(internalSku, StorefrontPlatform.LocalMock, out storeProductId);
        }

        /// <inheritdoc />
        public PurchaseReceipt InitiatePurchase(string internalSku)
        {
            EnsureInitialized();
            PurchaseAttemptCount++;

            if (!TryGetStoreProductId(internalSku, out string mockProductId))
            {
                string err = "Unknown LocalMock SKU '" + internalSku + "'.";
                OnPurchaseFailed?.Invoke(internalSku, err);
                return new PurchaseReceipt(
                    StorefrontPlatform.LocalMock,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    internalSku,
                    _account.AccountId,
                    PurchaseReceiptStatus.Failed,
                    err);
            }

            if (SimulateNextPurchaseFailure)
            {
                SimulateNextPurchaseFailure = false;
                string failErr = "Simulated LocalMock purchase failure.";
                OnPurchaseFailed?.Invoke(internalSku, failErr);
                return new PurchaseReceipt(
                    StorefrontPlatform.LocalMock,
                    string.Empty,
                    string.Empty,
                    mockProductId,
                    internalSku,
                    _account.AccountId,
                    PurchaseReceiptStatus.Failed,
                    failErr);
            }

            string txId = "MOCK_TX_" + (++_nextTxSequence).ToString("D6", CultureInfo.InvariantCulture);
            var receipt = new PurchaseReceipt(
                StorefrontPlatform.LocalMock,
                txId,
                txId,
                mockProductId,
                internalSku,
                _account.AccountId,
                PurchaseReceiptStatus.Purchased,
                "mock_signed_payload");

            EntitlementVerificationResult result = HandleIncomingReceipt(receipt);
            return result.ShouldAcknowledgePurchase
                ? receipt.WithStatus(PurchaseReceiptStatus.Acknowledged)
                : receipt.WithStatus(PurchaseReceiptStatus.Failed);
        }

        /// <summary>
        /// Replays an existing <see cref="PurchaseReceipt"/> to verify idempotent duplicate-receipt handling.
        /// </summary>
        public EntitlementVerificationResult ReplayReceipt(PurchaseReceipt duplicateReceipt)
        {
            return HandleIncomingReceipt(duplicateReceipt);
        }

        /// <summary>
        /// Simulates a store refund/chargeback against a previously granted receipt.
        /// </summary>
        public EntitlementVerificationResult SimulateRefund(PurchaseReceipt originalReceipt)
        {
            EnsureInitialized();
            EntitlementVerificationResult result = _verifier.ProcessRefund(_account, originalReceipt);
            LastVerificationResult = result;
            OnEntitlementResolved?.Invoke(result);
            return result;
        }

        /// <inheritdoc />
        public EntitlementVerificationResult HandleIncomingReceipt(PurchaseReceipt receipt)
        {
            EnsureInitialized();

            EntitlementVerificationResult result = _verifier.VerifyAndGrant(_account, receipt);
            LastVerificationResult = result;

            if (result.ShouldAcknowledgePurchase)
            {
                AcknowledgePurchase(result.Receipt);
            }
            else
            {
                OnPurchaseFailed?.Invoke(result.InternalSku, result.Reason);
            }

            OnEntitlementResolved?.Invoke(result);
            return result;
        }

        /// <inheritdoc />
        public bool AcknowledgePurchase(PurchaseReceipt receipt)
        {
            if (receipt == null || string.IsNullOrEmpty(receipt.IdempotencyKey))
            {
                return false;
            }

            _acknowledgedKeys.Add(receipt.IdempotencyKey);
            return true;
        }

        private void EnsureInitialized()
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException("LocalMockStorefrontProvider must be initialized before use.");
            }
        }
    }
}
