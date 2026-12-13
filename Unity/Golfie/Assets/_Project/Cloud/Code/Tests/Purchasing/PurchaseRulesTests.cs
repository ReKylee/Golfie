using System;
using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Cloud.Tests.Purchasing
{
    [Category("Unit")]
    public sealed class PurchaseRulesTests
    {
        private const long Now = 1_800_000_000;
        private const string Flow = "11223344556677889900aabbccddeeff";
        private const string Sku = "com.theclub.golfie.skin.green";
        private static readonly string Hash = RequestFingerprint.PurchaseToken("google-order");
        private static readonly SaveKey<int> Skin = SaveKeys.ItemCount(Sku);

        private static PreparePurchaseRequest Request() => new()
        {
            RequestId = Flow, ExpectedRulesVersion = "golfie_shop_core_v1",
            CatalogListingId = "green_skin", USku = Sku
        };

        private static EconomyRules Rules(bool includeCoins = false)
        {
            var definition = EconomyRulesTests.Definition();
            var catalog = definition.ShopCatalogs[0];
            catalog.Offers[0] = new OfferDefinition { CatalogListingId = "green_skin", USku = Sku, Kind = PurchaseKind.Iap };
            if (includeCoins) catalog.Items[0].Grants = new[]
            {
                catalog.Items[0].Grants[0],
                new GrantDefinition { Key = SaveKeys.Coins.Name, Amount = 100, Limit = int.MaxValue }
            };
            return new EconomyRules(definition);
        }

        private static PlayerData Authorized(bool includeCoins = false)
        {
            var data = new PlayerData(new());
            PurchaseRules.Prepare(data, Rules(includeCoins), Request(), Now, "owner", Now + 60, "original", "original-hash");
            return new PlayerData(new(data.Changes));
        }

        private static PurchaseResult Settle(PlayerData data, string hash, bool pending, int elapsed)
        {
            var terms = data.LoadMap(SaveKeys.PurchaseAuthorizations(Flow))[Flow];
            return PurchaseRules.Settle(data, Flow, terms, hash, pending,
                pending ? null : DateTimeOffset.FromUnixTimeSeconds(Now + elapsed), Now + elapsed);
        }

        [Test]
        public void ChangedCatalogRequiresARefreshBeforeAnyAuthorizationIsWritten()
        {
            var data = new PlayerData(new());
            var request = Request();
            request.ExpectedRulesVersion = "golfie_shop_core_v2";
            var checkout = PurchaseRules.Prepare(data, Rules(), request, Now, "owner", 0, "new", "new-hash");
            Assert.That(checkout.Status, Is.EqualTo(CheckoutStatus.StaleTerms));
            Assert.That(checkout.Id, Is.Null);
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void RetryingCheckoutCannotExtendTheSaleOrSwitchItsTerms()
        {
            var data = Authorized();
            var prior = data.LoadMap(SaveKeys.PurchaseAuthorizations(Flow))[Flow];
            var checkout = PurchaseRules.Resume(prior, Request(), Now + 40, "owner");
            Assert.That(checkout.ExpiresAt, Is.EqualTo(Now + 60));
            Assert.That(PurchaseCheckout.ValidId(checkout.Id), Is.True);
            Assert.That(checkout.Id, Is.EqualTo(Flow + prior.Nonce));
            var authorizations = data.LoadMap(SaveKeys.PurchaseAuthorizations(Flow));
            Assert.That(PurchaseRules.FindAuthorization(authorizations, Flow, Flow + Guid.Empty.ToString("N")), Is.Null);
            var changed = Request();
            changed.USku = "com.theclub.golfie.skin.other";
            Assert.Throws<InvalidOperationException>(() => PurchaseRules.Resume(prior, changed, Now + 50, "owner"));
            Assert.That(PurchaseRules.Resume(prior, Request(), Now + 60, "owner").Status, Is.EqualTo(CheckoutStatus.Unavailable));
            Assert.That(data.Changes, Is.Empty);
        }

        [TestCase(-1)]
        [TestCase(60)]
        public void OrderMustOriginateInsideTheApprovedWindow(int offset)
        {
            var data = Authorized();
            Assert.That(Settle(data, Hash, false, offset).Status, Is.EqualTo(PurchaseStatus.Rejected));
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void DeferredPaymentMaySettleLateOnlyForThePreviouslyBoundToken()
        {
            var data = Authorized();
            Assert.That(Settle(data, Hash, true, 1).Status, Is.EqualTo(PurchaseStatus.PendingPayment));
            Assert.That(data.Load(Skin), Is.Zero);
            data = new PlayerData(new(data.Changes));
            Assert.That(Settle(data, "another-token", false, 90).Status, Is.EqualTo(PurchaseStatus.Rejected));
            var grant = Settle(data, Hash, false, 90);
            Assert.That(grant.Status, Is.EqualTo(PurchaseStatus.Granted));
            Assert.That(grant.AssignmentId, Is.EqualTo("original"));
            Assert.That(grant.ConfigAssignmentHash, Is.EqualTo("original-hash"));
            Assert.That(data.Load(Skin), Is.EqualTo(1));
        }

        [Test]
        public void OnlyTheBoundDeferredPaymentCanCancelItsCheckout()
        {
            var data = Authorized();
            var key = SaveKeys.PurchaseAuthorizations(Flow);
            var profile = Flow + data.LoadMap(key)[Flow].Nonce;
            Assert.That(RefundReconciliation.CancelDeferred(data, profile, Hash, Sku), Is.False);
            Settle(data, Hash, true, 1);
            data = new PlayerData(new(data.Changes));
            Assert.That(PurchaseRules.Resume(data.LoadMap(key)[Flow], Request(), Now + 2, "owner").Status,
                Is.EqualTo(CheckoutStatus.Unavailable));
            Assert.That(RefundReconciliation.CancelDeferred(data, profile, "other-token", Sku), Is.False);
            Assert.That(RefundReconciliation.CancelDeferred(data, profile, Hash, "other-product"), Is.False);
            Assert.That(data.Changes, Is.Empty);
            Assert.That(RefundReconciliation.CancelDeferred(data, profile, Hash, Sku), Is.True);
            Assert.That(data.Changes.Keys, Is.EquivalentTo(new[] { key.Name, SaveKeys.Revision.Name }));
            data = new PlayerData(new(data.Changes));
            Assert.That(data.LoadMap(key), Is.Empty);
            Assert.That(RefundReconciliation.CancelDeferred(data, profile, Hash, Sku), Is.False);
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void ReceiptAndOwnershipCommitTogetherAndBlockASecondPayment()
        {
            var data = Authorized();
            Settle(data, Hash, false, 10);
            Assert.That(data.Changes.Keys, Is.EquivalentTo(new[]
            {
                SaveKeys.Revision.Name, SaveKeys.Progress.Name, SaveKeys.PurchaseBucket(Flow).Name,
                SaveKeys.PurchaseAuthorizations(Flow).Name, AdvertisementLedger.Key.Name
            }));
            data = new PlayerData(new(data.Changes));
            Assert.That(PurchaseRules.Replay(data, Flow, Hash).Status, Is.EqualTo(PurchaseStatus.AlreadyGranted));
            Assert.That(PurchaseRules.Replay(data, Flow, "another-token"), Is.Null);
            Assert.That(PurchaseRules.Prepare(data, Rules(), Request(), Now + 20, "owner", 0, "new", "new-hash").Status,
                Is.EqualTo(CheckoutStatus.Unavailable));
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void LaterOwnershipCannotBeOverwrittenByADeferredBundle()
        {
            var data = Authorized(true);
            data.Progress.Add(Skin.Name, 1);
            Assert.That(Settle(data, Hash, false, 10).Status, Is.EqualTo(PurchaseStatus.Rejected));
            Assert.That(data.Load(SaveKeys.Coins), Is.Zero);
            Assert.That(data.Changes, Is.Empty);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RefundOnlyReversesAttributableInventoryAndPreservesSubsequentOwnership(bool includeCoins)
        {
            var data = Authorized(includeCoins);
            var profile = Flow + data.LoadMap(SaveKeys.PurchaseAuthorizations(Flow))[Flow].Nonce;
            var grant = Settle(data, Hash, false, 2);
            Assert.That(grant.CatalogListingId, Is.EqualTo("green_skin"));
            Assert.That(grant.CoinsDelta, Is.EqualTo(includeCoins ? 100 : 0));
            Assert.That(grant.DiamondsDelta, Is.Zero);
            data = new PlayerData(new(data.Changes));
            data.Progress[SaveKeys.Coins.Name] = 27;
            Assert.That(RefundReconciliation.Revoke(data, profile, "another-token", Sku), Is.Null);
            Assert.That(data.Changes, Is.Empty);
            var receipt = RefundReconciliation.Revoke(data, profile, Hash, Sku);
            Assert.That(receipt.NeedsRefundReview, Is.EqualTo(includeCoins));
            Assert.That(data.Load(Skin), Is.Zero);
            Assert.That(data.Load(SaveKeys.Coins), Is.EqualTo(27));
            Assert.That(PurchaseRules.Replay(data, Flow, Hash).Reason, Is.EqualTo("order_refunded"));
            data = new PlayerData(new(data.Changes));
            data.Progress[Skin.Name] = 1;
            RefundReconciliation.Revoke(data, profile, Hash, Sku);
            Assert.That(data.Load(Skin), Is.EqualTo(1));
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void RefundBeforeDeliveryClosesTheFlowWithoutCreatingProgress()
        {
            var data = Authorized();
            var profile = Flow + data.LoadMap(SaveKeys.PurchaseAuthorizations(Flow))[Flow].Nonce;
            Assert.That(RefundReconciliation.Revoke(data, profile, Hash, "other-product"), Is.Null);
            Assert.That(data.Changes, Is.Empty);
            var receipt = RefundReconciliation.Revoke(data, profile, Hash, Sku);
            Assert.That(receipt.Refunded, Is.True);
            Assert.That(data.LoadMap(SaveKeys.PurchaseAuthorizations(Flow)), Is.Empty);
            Assert.That(data.Changes.ContainsKey(SaveKeys.Progress.Name), Is.False);
        }
    }
}
