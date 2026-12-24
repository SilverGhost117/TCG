using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Aethercrown.Unity.Economy.Storefront
{
    /// <summary>
    /// Supported storefront platforms.
    /// </summary>
    public enum StorefrontPlatform
    {
        /// <summary>Editor / automated test mock storefront.</summary>
        LocalMock = 0,

        /// <summary>Steam PC microtransactions (Steamworks).</summary>
        Steam = 1,

        /// <summary>Android Google Play Billing.</summary>
        GooglePlay = 2
    }

    /// <summary>
    /// Product categories sold in the cross-platform store catalog.
    /// </summary>
    public enum StoreProductCategory
    {
        /// <summary>Randomized 5-card pack bundle (subject to odds disclosure &amp; shared pity).</summary>
        PackBundle = 0,

        /// <summary>Seasonal cosmetic pass (card backs, emblems, titles — zero gameplay power).</summary>
        SeasonalCosmeticPass = 1,

        /// <summary>One-time per account starter / welcome bundle (enforced server-side across channels).</summary>
        StarterBundle = 2
    }

    /// <summary>
    /// Immutable platform-agnostic product SKU mapped to store-specific product IDs.
    /// </summary>
    public sealed class StoreProductDefinition
    {
        private readonly string[] _cosmeticIds;
        private readonly Dictionary<StorefrontPlatform, string> _storeProductIds;

        /// <summary>Gets the canonical platform-agnostic SKU (e.g. "packs_10", "pass_cosmetic_2026_s1").</summary>
        public string InternalSku { get; }

        /// <summary>Gets the localized display title.</summary>
        public string DisplayName { get; }

        /// <summary>Gets the player-facing product description.</summary>
        public string Description { get; }

        /// <summary>Gets the product category.</summary>
        public StoreProductCategory Category { get; }

        /// <summary>Gets the baseline USD reference price in integer cents (enforcing §6 parity across channels).</summary>
        public int ReferencePriceUsdCents { get; }

        /// <summary>Gets the number of unopened card packs granted by this SKU (0 for pure cosmetic passes).</summary>
        public int PackCount { get; }

        /// <summary>Gets the cosmetic IDs granted by this SKU.</summary>
        public IReadOnlyList<string> CosmeticIds { get; }

        /// <summary>Gets the associated SeasonId (if seasonal).</summary>
        public string SeasonId { get; }

        /// <summary>Gets whether this SKU may only be purchased once per account (Docs/PACK_ECONOMY.md §6 rule 7).</summary>
        public bool IsOneTimePerAccount { get; }

        /// <summary>Gets the read-only mapping from <see cref="StorefrontPlatform"/> to store-specific product ID.</summary>
        public IReadOnlyDictionary<StorefrontPlatform, string> StoreProductIds { get; }

        public StoreProductDefinition(
            string internalSku,
            string displayName,
            string description,
            StoreProductCategory category,
            int referencePriceUsdCents,
            int packCount,
            IReadOnlyList<string> cosmeticIds,
            string seasonId,
            bool isOneTimePerAccount,
            IDictionary<StorefrontPlatform, string> storeProductIds)
        {
            if (string.IsNullOrWhiteSpace(internalSku))
            {
                throw new ArgumentException("InternalSku cannot be null or whitespace.", nameof(internalSku));
            }

            if (storeProductIds == null || storeProductIds.Count == 0)
            {
                throw new ArgumentException("StoreProductIds must contain at least one platform mapping.", nameof(storeProductIds));
            }

            InternalSku = internalSku.Trim();
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? InternalSku : displayName.Trim();
            Description = description ?? string.Empty;
            Category = category;
            ReferencePriceUsdCents = referencePriceUsdCents < 0 ? 0 : referencePriceUsdCents;
            PackCount = packCount < 0 ? 0 : packCount;
            SeasonId = seasonId ?? string.Empty;
            IsOneTimePerAccount = isOneTimePerAccount;

            if (cosmeticIds == null || cosmeticIds.Count == 0)
            {
                _cosmeticIds = Array.Empty<string>();
            }
            else
            {
                _cosmeticIds = new string[cosmeticIds.Count];
                for (int i = 0; i < cosmeticIds.Count; i++)
                {
                    _cosmeticIds[i] = cosmeticIds[i] ?? string.Empty;
                }
            }

            CosmeticIds = Array.AsReadOnly(_cosmeticIds);

            _storeProductIds = new Dictionary<StorefrontPlatform, string>();
            foreach (KeyValuePair<StorefrontPlatform, string> kv in storeProductIds)
            {
                if (!string.IsNullOrWhiteSpace(kv.Value))
                {
                    _storeProductIds[kv.Key] = kv.Value.Trim();
                }
            }

            StoreProductIds = new ReadOnlyDictionary<StorefrontPlatform, string>(_storeProductIds);
        }

        /// <summary>Attempts to look up the store-specific product ID for <paramref name="platform"/>.</summary>
        public bool TryGetStoreProductId(StorefrontPlatform platform, out string storeProductId)
        {
            return _storeProductIds.TryGetValue(platform, out storeProductId);
        }
    }

    /// <summary>
    /// Single platform-agnostic product catalog mapping internal SKUs to Steam, Google Play, and LocalMock product IDs.
    /// </summary>
    public sealed class StoreProductCatalog
    {
        private readonly StoreProductDefinition[] _products;
        private readonly Dictionary<string, StoreProductDefinition> _byInternalSku;
        private readonly Dictionary<StorefrontPlatform, Dictionary<string, StoreProductDefinition>> _byPlatformProductId;

        /// <summary>Gets all registered products in deterministic order.</summary>
        public IReadOnlyList<StoreProductDefinition> Products { get; }

        public StoreProductCatalog(IEnumerable<StoreProductDefinition> products)
        {
            if (products == null)
            {
                throw new ArgumentNullException(nameof(products));
            }

            var list = new List<StoreProductDefinition>();
            _byInternalSku = new Dictionary<string, StoreProductDefinition>(StringComparer.Ordinal);
            _byPlatformProductId = new Dictionary<StorefrontPlatform, Dictionary<string, StoreProductDefinition>>();

            foreach (StoreProductDefinition product in products)
            {
                if (product == null)
                {
                    throw new ArgumentException("Catalog cannot contain null products.", nameof(products));
                }

                if (_byInternalSku.ContainsKey(product.InternalSku))
                {
                    throw new ArgumentException("Duplicate InternalSku '" + product.InternalSku + "'.", nameof(products));
                }

                _byInternalSku.Add(product.InternalSku, product);
                list.Add(product);

                foreach (KeyValuePair<StorefrontPlatform, string> mapping in product.StoreProductIds)
                {
                    if (!_byPlatformProductId.TryGetValue(mapping.Key, out Dictionary<string, StoreProductDefinition> platformMap))
                    {
                        platformMap = new Dictionary<string, StoreProductDefinition>(StringComparer.Ordinal);
                        _byPlatformProductId[mapping.Key] = platformMap;
                    }

                    if (platformMap.ContainsKey(mapping.Value))
                    {
                        throw new ArgumentException(
                            "Duplicate store product ID '" + mapping.Value + "' for platform " + mapping.Key + ".",
                            nameof(products));
                    }

                    platformMap.Add(mapping.Value, product);
                }
            }

            _products = list.ToArray();
            Products = Array.AsReadOnly(_products);
        }

        /// <summary>Looks up a product by its platform-agnostic <paramref name="internalSku"/>.</summary>
        public bool TryGetByInternalSku(string internalSku, out StoreProductDefinition product)
        {
            if (string.IsNullOrWhiteSpace(internalSku))
            {
                product = null;
                return false;
            }

            return _byInternalSku.TryGetValue(internalSku.Trim(), out product);
        }

        /// <summary>Maps an <paramref name="internalSku"/> to its store-specific product ID for <paramref name="platform"/>.</summary>
        public bool TryGetStoreProductId(string internalSku, StorefrontPlatform platform, out string storeProductId)
        {
            if (TryGetByInternalSku(internalSku, out StoreProductDefinition product))
            {
                return product.TryGetStoreProductId(platform, out storeProductId);
            }

            storeProductId = null;
            return false;
        }

        /// <summary>Resolves a platform-specific <paramref name="storeProductId"/> back to its canonical <see cref="StoreProductDefinition"/>.</summary>
        public bool TryResolveByStoreProductId(
            StorefrontPlatform platform,
            string storeProductId,
            out StoreProductDefinition product)
        {
            if (string.IsNullOrWhiteSpace(storeProductId)
                || !_byPlatformProductId.TryGetValue(platform, out Dictionary<string, StoreProductDefinition> platformMap))
            {
                product = null;
                return false;
            }

            return platformMap.TryGetValue(storeProductId.Trim(), out product);
        }

        /// <summary>
        /// Creates the default cross-platform Aethercrown catalog (10/25/50 pack bundles, seasonal cosmetic pass,
        /// and once-per-account Starter Welcome Bundle) honoring Docs/PACK_ECONOMY.md §6 parity.
        /// </summary>
        public static StoreProductCatalog CreateDefaultCatalog(string seasonId = "2026-S1")
        {
            string normalizedSeason = string.IsNullOrWhiteSpace(seasonId) ? "2026-S1" : seasonId.Trim();
            string seasonSlug = normalizedSeason.ToLowerInvariant().Replace('-', '_');

            return new StoreProductCatalog(new[]
            {
                new StoreProductDefinition(
                    internalSku: "packs_10",
                    displayName: "10 Ascension Packs",
                    description: "10 collectible 5-card Ascension Packs (Rare+ guaranteed in Slot 5; shared account pity).",
                    category: StoreProductCategory.PackBundle,
                    referencePriceUsdCents: 999,
                    packCount: 10,
                    cosmeticIds: Array.Empty<string>(),
                    seasonId: normalizedSeason,
                    isOneTimePerAccount: false,
                    storeProductIds: new Dictionary<StorefrontPlatform, string>
                    {
                        { StorefrontPlatform.LocalMock, "mock_packs_10" },
                        { StorefrontPlatform.Steam, "1001" },
                        { StorefrontPlatform.GooglePlay, "com.aethercrown.tcg.packs_10" }
                    }),

                new StoreProductDefinition(
                    internalSku: "packs_25",
                    displayName: "25 Ascension Packs",
                    description: "25 collectible 5-card Ascension Packs (Rare+ guaranteed in Slot 5; shared account pity).",
                    category: StoreProductCategory.PackBundle,
                    referencePriceUsdCents: 2499,
                    packCount: 25,
                    cosmeticIds: Array.Empty<string>(),
                    seasonId: normalizedSeason,
                    isOneTimePerAccount: false,
                    storeProductIds: new Dictionary<StorefrontPlatform, string>
                    {
                        { StorefrontPlatform.LocalMock, "mock_packs_25" },
                        { StorefrontPlatform.Steam, "1002" },
                        { StorefrontPlatform.GooglePlay, "com.aethercrown.tcg.packs_25" }
                    }),

                new StoreProductDefinition(
                    internalSku: "packs_50",
                    displayName: "50 Ascension Packs",
                    description: "50 collectible 5-card Ascension Packs (Rare+ guaranteed in Slot 5; shared account pity).",
                    category: StoreProductCategory.PackBundle,
                    referencePriceUsdCents: 4999,
                    packCount: 50,
                    cosmeticIds: Array.Empty<string>(),
                    seasonId: normalizedSeason,
                    isOneTimePerAccount: false,
                    storeProductIds: new Dictionary<StorefrontPlatform, string>
                    {
                        { StorefrontPlatform.LocalMock, "mock_packs_50" },
                        { StorefrontPlatform.Steam, "1003" },
                        { StorefrontPlatform.GooglePlay, "com.aethercrown.tcg.packs_50" }
                    }),

                new StoreProductDefinition(
                    internalSku: "pass_cosmetic_" + seasonSlug,
                    displayName: normalizedSeason + " Ascended Cosmetic Pass",
                    description: "Unlocks seasonal card backs, leader portraits, and battlefield cosmetics. Zero gameplay power.",
                    category: StoreProductCategory.SeasonalCosmeticPass,
                    referencePriceUsdCents: 999,
                    packCount: 0,
                    cosmeticIds: new[]
                    {
                        normalizedSeason + "_PASS_CARDBACK",
                        normalizedSeason + "_PASS_AVATAR_FRAME",
                        normalizedSeason + "_PASS_BATTLEMAT"
                    },
                    seasonId: normalizedSeason,
                    isOneTimePerAccount: true,
                    storeProductIds: new Dictionary<StorefrontPlatform, string>
                    {
                        { StorefrontPlatform.LocalMock, "mock_pass_" + seasonSlug },
                        { StorefrontPlatform.Steam, "2001" },
                        { StorefrontPlatform.GooglePlay, "com.aethercrown.tcg.pass_" + seasonSlug }
                    }),

                new StoreProductDefinition(
                    internalSku: "starter_bundle_welcome",
                    displayName: "Aethelgard Welcome Bundle",
                    description: "One-time per account bundle: 10 Ascension Packs + Sovereign Welcome Card Back.",
                    category: StoreProductCategory.StarterBundle,
                    referencePriceUsdCents: 499,
                    packCount: 10,
                    cosmeticIds: new[] { "WELCOME_CARDBACK_SOVEREIGN" },
                    seasonId: normalizedSeason,
                    isOneTimePerAccount: true,
                    storeProductIds: new Dictionary<StorefrontPlatform, string>
                    {
                        { StorefrontPlatform.LocalMock, "mock_starter_welcome" },
                        { StorefrontPlatform.Steam, "3001" },
                        { StorefrontPlatform.GooglePlay, "com.aethercrown.tcg.starter_welcome" }
                    })
            });
        }
    }
}
