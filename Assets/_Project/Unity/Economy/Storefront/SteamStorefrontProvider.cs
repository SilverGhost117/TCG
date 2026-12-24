using System;
using System.Collections.Generic;
using System.Globalization;

namespace Aethercrown.Unity.Economy.Storefront
{
    /// <summary>
    /// Steamworks microtransactions adapter for PC builds (InitTxn -&gt; MicroTxnAuthorizationResponse -&gt; FinalizeTxn),
    /// exposing Steam AI 2D Art disclosure metadata hooks and enforcing Docs/PACK_ECONOMY.md §6 closed-economy parity
    /// (zero Steam Inventory/Community Market trading).
    /// </summary>
    public sealed class SteamStorefrontProvider : IStorefrontProvider
    {
        /// <summary>
        /// Standard Steam store AI-generated content disclosure statement matching GDD Section 8.
        /// </summary>
        public const string DefaultSteamAi2DArtDisclosure =
            "AI-Generated Content Disclosure: Select pre-generated 2D card illustrations in Aethercrown: Ascension " +
            "were created using curated AI-assisted art pipelines under studio art direction and hand-reviewed prior to release. " +
            "No live runtime AI generation occurs during gameplay.";

        private readonly HashSet<string> _finalizedOrderIds = new HashSet<string>(StringComparer.Ordinal);
        private StoreProductCatalog _catalog;
        private IEntitlementVerifier _verifier;
        private PlayerCollectionState _account;
        private ulong _nextOrderSequence = 100000UL;

        /// <inheritdoc />
        public StorefrontPlatform Platform => StorefrontPlatform.Steam;

        /// <inheritdoc />
        public bool IsInitialized { get; private set; }

        /// <inheritdoc />
        public StoreComplianceMetadata ComplianceMetadata { get; }

        /// <summary>Gets or sets the Steam AppId configured for microtransaction requests.</summary>
        public uint SteamAppId { get; }

        /// <inheritdoc />
        public event Action<EntitlementVerificationResult> OnEntitlementResolved;

        /// <inheritdoc />
        public event Action<string, string> OnPurchaseFailed;

        /// <summary>Raised when Steamworks InitTxn should be dispatched to the game backend.</summary>
        public event Action<PurchaseReceipt> OnSteamInitTransactionRequested;

        /// <summary>Raised when Steamworks FinalizeTxn completes for an authorized order.</summary>
        public event Action<string> OnSteamOrderFinalized;

        public SteamStorefrontProvider(uint steamAppId = 0u, string customAiArtDisclosure = null)
        {
            SteamAppId = steamAppId;
            ComplianceMetadata = new StoreComplianceMetadata(
                requiresRandomizedOddsDisclosure: true,
                requiresAiArtDisclosure: true,
                usesPreGeneratedAi2DArt: true,
                usesLiveRuntimeAiGeneration: false,
                supportsMarketplaceTrading: false,
                aiArtDisclosureStatement: string.IsNullOrWhiteSpace(customAiArtDisclosure)
                    ? DefaultSteamAi2DArtDisclosure
                    : customAiArtDisclosure.Trim());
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

            return _catalog.TryGetStoreProductId(internalSku, StorefrontPlatform.Steam, out storeProductId);
        }

        /// <inheritdoc />
        public PurchaseReceipt InitiatePurchase(string internalSku)
        {
            EnsureInitialized();

            if (!TryGetStoreProductId(internalSku, out string steamItemDefId))
            {
                string err = "SKU '" + internalSku + "' has no Steam item mapping.";
                OnPurchaseFailed?.Invoke(internalSku, err);
                return new PurchaseReceipt(
                    StorefrontPlatform.Steam,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    internalSku,
                    _account.AccountId,
                    PurchaseReceiptStatus.Failed,
                    err);
            }

            string orderId = "STEAM_" + SteamAppId.ToString(CultureInfo.InvariantCulture) + "_" + (++_nextOrderSequence).ToString(CultureInfo.InvariantCulture);
            var pending = new PurchaseReceipt(
                StorefrontPlatform.Steam,
                orderId,
                orderId,
                steamItemDefId,
                internalSku,
                _account.AccountId,
                PurchaseReceiptStatus.Pending);

#if STEAMWORKS_NET && (UNITY_STANDALONE || UNITY_EDITOR)
            // Hook point: Steamworks.Callback<Steamworks.MicroTxnAuthorizationResponse_t> routes back into
            // HandleMicroTxnAuthorizationResponse(orderId, authorized, storeProductId).
#endif
            OnSteamInitTransactionRequested?.Invoke(pending);
            return pending;
        }

        /// <summary>
        /// Callback invoked when Steamworks fires MicroTxnAuthorizationResponse_t after Steam Overlay checkout.
        /// </summary>
        public EntitlementVerificationResult HandleMicroTxnAuthorizationResponse(
            string orderId,
            string steamProductId,
            bool authorized,
            string rawAuthPayload = "")
        {
            EnsureInitialized();

            string internalSku = _catalog.TryResolveByStoreProductId(StorefrontPlatform.Steam, steamProductId, out StoreProductDefinition prod)
                ? prod.InternalSku
                : string.Empty;

            if (!authorized)
            {
                OnPurchaseFailed?.Invoke(internalSku, "Steam overlay purchase cancelled by user.");
                var cancelled = new PurchaseReceipt(
                    StorefrontPlatform.Steam,
                    orderId,
                    orderId,
                    steamProductId,
                    internalSku,
                    _account.AccountId,
                    PurchaseReceiptStatus.Cancelled,
                    rawAuthPayload);
                return new EntitlementVerificationResult(
                    EntitlementVerificationStatus.RejectedInvalidReceipt,
                    "Steam transaction was not authorized by user.",
                    cancelled,
                    internalSku,
                    0,
                    Array.Empty<string>());
            }

            var receipt = new PurchaseReceipt(
                StorefrontPlatform.Steam,
                orderId,
                orderId,
                steamProductId,
                internalSku,
                _account.AccountId,
                PurchaseReceiptStatus.Purchased,
                rawAuthPayload);

            return HandleIncomingReceipt(receipt);
        }

        /// <inheritdoc />
        public EntitlementVerificationResult HandleIncomingReceipt(PurchaseReceipt receipt)
        {
            EnsureInitialized();

            EntitlementVerificationResult result = _verifier.VerifyAndGrant(_account, receipt);
            if (result.ShouldAcknowledgePurchase)
            {
                AcknowledgePurchase(result.Receipt);
            }

            OnEntitlementResolved?.Invoke(result);
            return result;
        }

        /// <inheritdoc />
        public bool AcknowledgePurchase(PurchaseReceipt receipt)
        {
            if (receipt == null || string.IsNullOrEmpty(receipt.TransactionId))
            {
                return false;
            }

            // Steam FinalizeTxn equivalent (idempotent tracking of finalized order IDs).
            if (_finalizedOrderIds.Add(receipt.TransactionId))
            {
                OnSteamOrderFinalized?.Invoke(receipt.TransactionId);
            }

            return true;
        }

        /// <summary>Returns true if Steam FinalizeTxn has been completed for <paramref name="orderId"/>.</summary>
        public bool IsOrderFinalized(string orderId)
        {
            return !string.IsNullOrEmpty(orderId) && _finalizedOrderIds.Contains(orderId);
        }

        private void EnsureInitialized()
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException("SteamStorefrontProvider must be initialized before use.");
            }
        }
    }
}
