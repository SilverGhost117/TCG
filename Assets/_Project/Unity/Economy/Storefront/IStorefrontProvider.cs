using System;

namespace Aethercrown.Unity.Economy.Storefront
{
    /// <summary>
    /// Storefront-specific compliance metadata (Steam AI 2D art disclosure, randomized odds disclosure,
    /// and closed account-bound economy rules per Docs/PACK_ECONOMY.md §6).
    /// </summary>
    public sealed class StoreComplianceMetadata
    {
        /// <summary>Gets whether the platform requires an in-client randomized item odds disclosure.</summary>
        public bool RequiresRandomizedOddsDisclosure { get; }

        /// <summary>Gets whether this platform surfaces Steam AI-generated 2D card art disclosure metadata.</summary>
        public bool RequiresAiArtDisclosure { get; }

        /// <summary>Gets whether pre-generated AI-assisted 2D card artwork is used in card portraits.</summary>
        public bool UsesPreGeneratedAi2DArt { get; }

        /// <summary>Gets whether live runtime AI generation is used (always false for Aethercrown).</summary>
        public bool UsesLiveRuntimeAiGeneration { get; }

        /// <summary>Gets whether cards/packs are tradable on Steam Inventory/Community Market (always false per §6 rule 3).</summary>
        public bool SupportsMarketplaceTrading { get; }

        /// <summary>Gets the store-compliant AI 2D art disclosure statement.</summary>
        public string AiArtDisclosureStatement { get; }

        public StoreComplianceMetadata(
            bool requiresRandomizedOddsDisclosure,
            bool requiresAiArtDisclosure,
            bool usesPreGeneratedAi2DArt,
            bool usesLiveRuntimeAiGeneration,
            bool supportsMarketplaceTrading,
            string aiArtDisclosureStatement)
        {
            RequiresRandomizedOddsDisclosure = requiresRandomizedOddsDisclosure;
            RequiresAiArtDisclosure = requiresAiArtDisclosure;
            UsesPreGeneratedAi2DArt = usesPreGeneratedAi2DArt;
            UsesLiveRuntimeAiGeneration = usesLiveRuntimeAiGeneration;
            SupportsMarketplaceTrading = supportsMarketplaceTrading;
            AiArtDisclosureStatement = aiArtDisclosureStatement ?? string.Empty;
        }
    }

    /// <summary>
    /// Platform-agnostic storefront interface implemented by <see cref="SteamStorefrontProvider"/>,
    /// <see cref="GooglePlayStorefrontProvider"/>, and <see cref="LocalMockStorefrontProvider"/>.
    /// </summary>
    public interface IStorefrontProvider
    {
        /// <summary>Gets the target platform represented by this storefront provider.</summary>
        StorefrontPlatform Platform { get; }

        /// <summary>Gets whether <see cref="Initialize"/> has completed.</summary>
        bool IsInitialized { get; }

        /// <summary>Gets the platform compliance and disclosure metadata.</summary>
        StoreComplianceMetadata ComplianceMetadata { get; }

        /// <summary>Raised when a store purchase yields a verified/acknowledged entitlement result.</summary>
        event Action<EntitlementVerificationResult> OnEntitlementResolved;

        /// <summary>Raised when a store purchase fails or is cancelled before entitlement fulfillment.</summary>
        event Action<string, string> OnPurchaseFailed;

        /// <summary>Initializes this storefront provider with the shared product catalog, idempotent verifier, and target account.</summary>
        void Initialize(
            StoreProductCatalog catalog,
            IEntitlementVerifier entitlementVerifier,
            PlayerCollectionState account);

        /// <summary>Maps an internal SKU to this storefront's platform-specific product ID.</summary>
        bool TryGetStoreProductId(string internalSku, out string storeProductId);

        /// <summary>Initiates a purchase for <paramref name="internalSku"/> and returns the initial <see cref="PurchaseReceipt"/>.</summary>
        PurchaseReceipt InitiatePurchase(string internalSku);

        /// <summary>Routes an incoming platform receipt through <see cref="IEntitlementVerifier"/> and triggers acknowledgement if required.</summary>
        EntitlementVerificationResult HandleIncomingReceipt(PurchaseReceipt receipt);

        /// <summary>Acknowledges/finalizes a fulfilled receipt with the platform storefront.</summary>
        bool AcknowledgePurchase(PurchaseReceipt receipt);
    }
}
