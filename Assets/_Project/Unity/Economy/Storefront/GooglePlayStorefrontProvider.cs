using System;
using System.Collections.Generic;
using System.Globalization;

namespace Aethercrown.Unity.Economy.Storefront
{
    /// <summary>
    /// Optional Android Google Play Billing native bridge hook (wraps BillingClient.launchBillingFlow
    /// and BillingClient.acknowledgePurchase / consumeAsync on Android builds).
    /// </summary>
    public interface IGooglePlayBillingBridge
    {
        /// <summary>Launches the Google Play Billing sheet for <paramref name="googlePlayProductId"/>.</summary>
        bool LaunchBillingFlow(string googlePlayProductId, string obfuscatedAccountId);

        /// <summary>Acknowledges or consumes a verified <paramref name="purchaseToken"/> with Google Play Billing.</summary>
        bool AcknowledgeOrConsumePurchase(string googlePlayProductId, string purchaseToken, bool isConsumable);
    }

    /// <summary>
    /// Google Play Billing storefront adapter using #if UNITY_ANDROID compilation guards,
    /// server-side purchase-token verification hooks via <see cref="IEntitlementVerifier"/>,
    /// and idempotent purchase acknowledgement flow (preventing 3-day auto-refunds and double-grants).
    /// </summary>
    public sealed class GooglePlayStorefrontProvider : IStorefrontProvider
    {
        private readonly HashSet<string> _acknowledgedTokens = new HashSet<string>(StringComparer.Ordinal);
        private readonly IGooglePlayBillingBridge _androidBillingBridge;
        private StoreProductCatalog _catalog;
        private IEntitlementVerifier _verifier;
        private PlayerCollectionState _account;
        private ulong _nextOrderSequence = 500000UL;

        /// <inheritdoc />
        public StorefrontPlatform Platform => StorefrontPlatform.GooglePlay;

        /// <inheritdoc />
        public bool IsInitialized { get; private set; }

        /// <inheritdoc />
        public StoreComplianceMetadata ComplianceMetadata { get; }

        /// <inheritdoc />
        public event Action<EntitlementVerificationResult> OnEntitlementResolved;

        /// <inheritdoc />
        public event Action<string, string> OnPurchaseFailed;

        /// <summary>Raised when a Google Play purchase token is acknowledged after verification.</summary>
        public event Action<string, string> OnPurchaseTokenAcknowledged;

        public GooglePlayStorefrontProvider(IGooglePlayBillingBridge androidBillingBridge = null)
        {
            _androidBillingBridge = androidBillingBridge;
            ComplianceMetadata = new StoreComplianceMetadata(
                requiresRandomizedOddsDisclosure: true,
                requiresAiArtDisclosure: false,
                usesPreGeneratedAi2DArt: true,
                usesLiveRuntimeAiGeneration: false,
                supportsMarketplaceTrading: false,
                aiArtDisclosureStatement: string.Empty);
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

            return _catalog.TryGetStoreProductId(internalSku, StorefrontPlatform.GooglePlay, out storeProductId);
        }

        /// <inheritdoc />
        public PurchaseReceipt InitiatePurchase(string internalSku)
        {
            EnsureInitialized();

            if (!TryGetStoreProductId(internalSku, out string gpProductId))
            {
                string err = "SKU '" + internalSku + "' has no Google Play product ID mapping.";
                OnPurchaseFailed?.Invoke(internalSku, err);
                return new PurchaseReceipt(
                    StorefrontPlatform.GooglePlay,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    internalSku,
                    _account.AccountId,
                    PurchaseReceiptStatus.Failed,
                    err);
            }

            string orderId = "GPA.0000-" + (++_nextOrderSequence).ToString(CultureInfo.InvariantCulture);

#if UNITY_ANDROID
            if (_androidBillingBridge != null)
            {
                bool launched = _androidBillingBridge.LaunchBillingFlow(gpProductId, _account.AccountId);
                if (!launched)
                {
                    string launchErr = "Google Play Billing flow failed to launch for '" + gpProductId + "'.";
                    OnPurchaseFailed?.Invoke(internalSku, launchErr);
                    return new PurchaseReceipt(
                        StorefrontPlatform.GooglePlay,
                        orderId,
                        string.Empty,
                        gpProductId,
                        internalSku,
                        _account.AccountId,
                        PurchaseReceiptStatus.Failed,
                        launchErr);
                }
            }

            return new PurchaseReceipt(
                StorefrontPlatform.GooglePlay,
                orderId,
                string.Empty,
                gpProductId,
                internalSku,
                _account.AccountId,
                PurchaseReceiptStatus.Pending);
#else
            string nonAndroidErr =
                "GooglePlayStorefrontProvider.InitiatePurchase requires an Android build (#if UNITY_ANDROID). " +
                "Use LocalMockStorefrontProvider in the Unity Editor or SteamStorefrontProvider on PC.";
            OnPurchaseFailed?.Invoke(internalSku, nonAndroidErr);
            return new PurchaseReceipt(
                StorefrontPlatform.GooglePlay,
                orderId,
                string.Empty,
                gpProductId,
                internalSku,
                _account.AccountId,
                PurchaseReceiptStatus.Failed,
                nonAndroidErr);
#endif
        }

        /// <summary>
        /// Entry point invoked by Google Play Billing's PurchasesUpdatedListener once Android returns a
        /// <paramref name="purchaseToken"/>. Routes the token through <see cref="IEntitlementVerifier"/>
        /// and executes acknowledgement only when verification succeeds or confirms an already-granted duplicate.
        /// </summary>
        public EntitlementVerificationResult HandleGooglePlayPurchaseToken(
            string googleOrderId,
            string googlePlayProductId,
            string purchaseToken,
            string rawSignedJson = "")
        {
            EnsureInitialized();

            string internalSku = _catalog.TryResolveByStoreProductId(StorefrontPlatform.GooglePlay, googlePlayProductId, out StoreProductDefinition prod)
                ? prod.InternalSku
                : string.Empty;

            var receipt = new PurchaseReceipt(
                StorefrontPlatform.GooglePlay,
                googleOrderId,
                purchaseToken,
                googlePlayProductId,
                internalSku,
                _account.AccountId,
                PurchaseReceiptStatus.Purchased,
                rawSignedJson);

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
            if (receipt == null || string.IsNullOrEmpty(receipt.PurchaseToken))
            {
                return false;
            }

            bool isConsumable = _catalog != null
                && _catalog.TryResolveByStoreProductId(StorefrontPlatform.GooglePlay, receipt.ProductId, out StoreProductDefinition prod)
                && prod.Category == StoreProductCategory.PackBundle;

#if UNITY_ANDROID
            if (_androidBillingBridge != null)
            {
                bool ackedNative = _androidBillingBridge.AcknowledgeOrConsumePurchase(
                    receipt.ProductId,
                    receipt.PurchaseToken,
                    isConsumable);
                if (!ackedNative)
                {
                    return false;
                }
            }
#endif

            if (_acknowledgedTokens.Add(receipt.PurchaseToken))
            {
                OnPurchaseTokenAcknowledged?.Invoke(receipt.ProductId, receipt.PurchaseToken);
            }

            return true;
        }

        /// <summary>Returns true if <paramref name="purchaseToken"/> has been acknowledged.</summary>
        public bool IsPurchaseTokenAcknowledged(string purchaseToken)
        {
            return !string.IsNullOrEmpty(purchaseToken) && _acknowledgedTokens.Contains(purchaseToken);
        }

        private void EnsureInitialized()
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException("GooglePlayStorefrontProvider must be initialized before use.");
            }
        }
    }
}
