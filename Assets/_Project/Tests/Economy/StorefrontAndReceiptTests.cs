using System;
using Aethercrown.Unity.Economy;
using Aethercrown.Unity.Economy.Storefront;
using NUnit.Framework;

namespace Aethercrown.Tests.Economy
{
    [TestFixture]
    public sealed class StorefrontAndReceiptTests
    {
        private sealed class RejectingPlatformValidator : IPlatformReceiptValidator
        {
            public bool Allow { get; set; }

            public bool ValidateReceipt(PurchaseReceipt receipt, out string failureReason)
            {
                if (Allow)
                {
                    failureReason = string.Empty;
                    return true;
                }

                failureReason = "Invalid purchase token signature.";
                return false;
            }
        }

        private StoreProductCatalog _catalog;
        private PlayerCollectionState _account;
        private IdempotentEntitlementService _entitlementService;

        [SetUp]
        public void SetUp()
        {
            _catalog = StoreProductCatalog.CreateDefaultCatalog("2026-S1");
            _account = new PlayerCollectionState("PLAYER_001");
            _entitlementService = new IdempotentEntitlementService(_catalog);
        }

        [Test]
        public void StoreProductCatalog_MapsInternalSkusBidirectionallyAcrossLocalMockSteamAndGooglePlay()
        {
            string[] skus = { "packs_10", "packs_25", "packs_50", "pass_cosmetic_2026_s1", "starter_bundle_welcome" };
            StorefrontPlatform[] platforms = { StorefrontPlatform.LocalMock, StorefrontPlatform.Steam, StorefrontPlatform.GooglePlay };

            for (int i = 0; i < skus.Length; i++)
            {
                string sku = skus[i];
                Assert.IsTrue(_catalog.TryGetByInternalSku(sku, out StoreProductDefinition def));

                for (int p = 0; p < platforms.Length; p++)
                {
                    StorefrontPlatform platform = platforms[p];
                    Assert.IsTrue(_catalog.TryGetStoreProductId(sku, platform, out string storeId));
                    Assert.IsFalse(string.IsNullOrEmpty(storeId));

                    Assert.IsTrue(_catalog.TryResolveByStoreProductId(platform, storeId, out StoreProductDefinition resolved));
                    Assert.AreEqual(def.InternalSku, resolved.InternalSku);
                }
            }

            Assert.IsTrue(_catalog.TryGetStoreProductId("packs_10", StorefrontPlatform.Steam, out string steam10));
            Assert.AreEqual("1001", steam10);
            Assert.IsTrue(_catalog.TryGetStoreProductId("packs_10", StorefrontPlatform.GooglePlay, out string gp10));
            Assert.AreEqual("com.aethercrown.tcg.packs_10", gp10);
        }

        [Test]
        public void LocalMockStorefront_IdempotentReceiptsNeverDoubleGrantAndEnforceOneTimeCapsAndRefunds()
        {
            var mockStore = new LocalMockStorefrontProvider();
            mockStore.Initialize(_catalog, _entitlementService, _account);

            // 1. Purchase packs_10 -> grants exactly 10 packs and acknowledges.
            PurchaseReceipt receipt = mockStore.InitiatePurchase("packs_10");
            Assert.AreEqual(PurchaseReceiptStatus.Acknowledged, receipt.Status);
            Assert.AreEqual(10, _account.UnopenedPackCount);
            Assert.AreEqual(1, mockStore.AcknowledgedCount);
            Assert.AreEqual(EntitlementVerificationStatus.Granted, mockStore.LastVerificationResult.Status);

            // 2. Replay the exact same receipt 3 times -> MUST NOT double-grant packs!
            for (int retry = 0; retry < 3; retry++)
            {
                EntitlementVerificationResult replay = mockStore.ReplayReceipt(receipt);
                Assert.AreEqual(EntitlementVerificationStatus.DuplicateAlreadyGranted, replay.Status);
                Assert.AreEqual(0, replay.PacksGranted);
                Assert.IsTrue(replay.ShouldAcknowledgePurchase);
            }

            Assert.AreEqual(10, _account.UnopenedPackCount, "Duplicate receipts must never double-grant packs.");

            // 3. One-time starter bundle can only be claimed once per account, even with a fresh transaction ID!
            PurchaseReceipt starter1 = mockStore.InitiatePurchase("starter_bundle_welcome");
            Assert.AreEqual(PurchaseReceiptStatus.Acknowledged, starter1.Status);
            Assert.AreEqual(20, _account.UnopenedPackCount);
            Assert.IsTrue(_account.OwnsCosmetic("WELCOME_CARDBACK_SOVEREIGN"));

            PurchaseReceipt starter2 = mockStore.InitiatePurchase("starter_bundle_welcome");
            Assert.AreEqual(PurchaseReceiptStatus.Failed, starter2.Status);
            Assert.AreEqual(EntitlementVerificationStatus.RejectedOneTimeLimitReached, mockStore.LastVerificationResult.Status);
            Assert.AreEqual(20, _account.UnopenedPackCount);

            // 4. Refund revokes unopened packs safely (Docs/PACK_ECONOMY.md §6 rule 6) and never goes negative.
            EntitlementVerificationResult refund = mockStore.SimulateRefund(receipt);
            Assert.AreEqual(EntitlementVerificationStatus.RefundRevoked, refund.Status);
            Assert.AreEqual(10, refund.PacksRevoked);
            Assert.AreEqual(10, _account.UnopenedPackCount);
        }

        [Test]
        public void SteamStorefront_MicroTxnFlow_Idempotency_AndAi2DArtDisclosureMetadata()
        {
            var steam = new SteamStorefrontProvider(steamAppId: 123456u);
            steam.Initialize(_catalog, _entitlementService, _account);

            // Verify Steam AI 2D art disclosure & closed-economy metadata hooks.
            Assert.IsTrue(steam.ComplianceMetadata.RequiresRandomizedOddsDisclosure);
            Assert.IsTrue(steam.ComplianceMetadata.RequiresAiArtDisclosure);
            Assert.IsTrue(steam.ComplianceMetadata.UsesPreGeneratedAi2DArt);
            Assert.IsFalse(steam.ComplianceMetadata.UsesLiveRuntimeAiGeneration);
            Assert.IsFalse(steam.ComplianceMetadata.SupportsMarketplaceTrading);
            Assert.IsTrue(steam.ComplianceMetadata.AiArtDisclosureStatement.Contains("2D card illustrations"));

            // Begin InitTxn -> Pending receipt
            PurchaseReceipt pending = steam.InitiatePurchase("packs_25");
            Assert.AreEqual(PurchaseReceiptStatus.Pending, pending.Status);
            Assert.AreEqual("1002", pending.ProductId);
            Assert.AreEqual(0, _account.UnopenedPackCount);

            // User cancels in Steam Overlay -> 0 packs granted, not finalized
            EntitlementVerificationResult cancelled = steam.HandleMicroTxnAuthorizationResponse(
                pending.TransactionId,
                pending.ProductId,
                authorized: false);
            Assert.AreEqual(EntitlementVerificationStatus.RejectedInvalidReceipt, cancelled.Status);
            Assert.AreEqual(0, _account.UnopenedPackCount);
            Assert.IsFalse(steam.IsOrderFinalized(pending.TransactionId));

            // User authorizes -> grants 25 packs and finalizes order
            EntitlementVerificationResult granted = steam.HandleMicroTxnAuthorizationResponse(
                pending.TransactionId,
                pending.ProductId,
                authorized: true);
            Assert.AreEqual(EntitlementVerificationStatus.Granted, granted.Status);
            Assert.AreEqual(25, granted.PacksGranted);
            Assert.AreEqual(25, _account.UnopenedPackCount);
            Assert.IsTrue(steam.IsOrderFinalized(pending.TransactionId));

            // Retried Steam callback for same OrderId -> idempotent, zero extra packs!
            EntitlementVerificationResult duplicate = steam.HandleMicroTxnAuthorizationResponse(
                pending.TransactionId,
                pending.ProductId,
                authorized: true);
            Assert.AreEqual(EntitlementVerificationStatus.DuplicateAlreadyGranted, duplicate.Status);
            Assert.AreEqual(0, duplicate.PacksGranted);
            Assert.AreEqual(25, _account.UnopenedPackCount);
        }

        [Test]
        public void GooglePlayStorefront_PurchaseTokenVerification_Acknowledgement_AndSharedAccountPity()
        {
            var tokenValidator = new RejectingPlatformValidator { Allow = false };
            var strictVerifier = new IdempotentEntitlementService(_catalog, tokenValidator);
            var googlePlay = new GooglePlayStorefrontProvider();
            googlePlay.Initialize(_catalog, strictVerifier, _account);

            // 1. Invalid purchase token fails server verification and is NOT acknowledged.
            EntitlementVerificationResult rejected = googlePlay.HandleGooglePlayPurchaseToken(
                "GPA.1111-2222-3333-00001",
                "com.aethercrown.tcg.packs_10",
                "gp_token_bad_sig");
            Assert.AreEqual(EntitlementVerificationStatus.RejectedPlatformVerificationFailed, rejected.Status);
            Assert.AreEqual(0, _account.UnopenedPackCount);
            Assert.IsFalse(googlePlay.IsPurchaseTokenAcknowledged("gp_token_bad_sig"));

            // 2. Valid purchase token grants 10 packs AND acknowledges token.
            tokenValidator.Allow = true;
            EntitlementVerificationResult granted = googlePlay.HandleGooglePlayPurchaseToken(
                "GPA.1111-2222-3333-00002",
                "com.aethercrown.tcg.packs_10",
                "gp_token_valid_001");
            Assert.AreEqual(EntitlementVerificationStatus.Granted, granted.Status);
            Assert.AreEqual(10, granted.PacksGranted);
            Assert.AreEqual(10, _account.UnopenedPackCount);
            Assert.IsTrue(googlePlay.IsPurchaseTokenAcknowledged("gp_token_valid_001"));

            // 3. Duplicate Google Play purchase-token delivery does NOT double-grant, still acknowledges safely.
            EntitlementVerificationResult retry = googlePlay.HandleGooglePlayPurchaseToken(
                "GPA.1111-2222-3333-00002",
                "com.aethercrown.tcg.packs_10",
                "gp_token_valid_001");
            Assert.AreEqual(EntitlementVerificationStatus.DuplicateAlreadyGranted, retry.Status);
            Assert.AreEqual(0, retry.PacksGranted);
            Assert.IsTrue(retry.ShouldAcknowledgePurchase);
            Assert.AreEqual(10, _account.UnopenedPackCount);

            // 4. Seasonal cosmetic pass via Google Play unlocks cosmetics without altering pity/packs.
            EntitlementVerificationResult passRes = googlePlay.HandleGooglePlayPurchaseToken(
                "GPA.1111-2222-3333-00003",
                "com.aethercrown.tcg.pass_2026_s1",
                "gp_token_pass_001");
            Assert.AreEqual(EntitlementVerificationStatus.Granted, passRes.Status);
            Assert.AreEqual(0, passRes.PacksGranted);
            Assert.IsTrue(_account.OwnsCosmetic("2026-S1_PASS_CARDBACK"));
            Assert.IsTrue(googlePlay.IsPurchaseTokenAcknowledged("gp_token_pass_001"));
        }
    }
}
