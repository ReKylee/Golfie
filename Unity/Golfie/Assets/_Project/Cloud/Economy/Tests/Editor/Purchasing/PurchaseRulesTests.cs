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
            var data = new PlayerData();
            PurchaseRules.Prepare(data, Rules(includeCoins), Request(), Now, "owner", Now + 60);
            return new PlayerData(data.Changes);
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
            var data = new PlayerData();
            var request = Request();
            request.ExpectedRulesVersion = "golfie_shop_core_v2";
            var checkout = PurchaseRules.Prepare(data, Rules(), request, Now, "owner", 0);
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
            var changed = Request();
            changed.USku = "com.theclub.golfie.skin.other";
            Assert.Throws<InvalidOperationException>(() => PurchaseRules.Resume(prior, changed, Now + 50, "owner"));
            Assert.Throws<InvalidOperationException>(() => PurchaseRules.Resume(prior, Request(), Now + 60, "owner"));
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
            data = new PlayerData(data.Changes);
            Assert.That(Settle(data, "another-token", false, 90).Status, Is.EqualTo(PurchaseStatus.Rejected));
            Assert.That(Settle(data, Hash, false, 90).Status, Is.EqualTo(PurchaseStatus.Granted));
            Assert.That(data.Load(Skin), Is.EqualTo(1));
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
            data = new PlayerData(data.Changes);
            Assert.That(PurchaseRules.Replay(data, Flow, Hash).Status, Is.EqualTo(PurchaseStatus.AlreadyGranted));
            Assert.That(PurchaseRules.Replay(data, Flow, "another-token"), Is.Null);
            Assert.Throws<InvalidOperationException>(() => PurchaseRules.Prepare(data, Rules(), Request(), Now + 20, "owner", 0));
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
            Settle(data, Hash, false, 2);
            data = new PlayerData(data.Changes);
            data.Progress[SaveKeys.Coins.Name] = 27;
            Assert.That(RefundReconciliation.Revoke(data, Flow, "another-token"), Is.Null);
            Assert.That(data.Changes, Is.Empty);
            var receipt = RefundReconciliation.Revoke(data, Flow, Hash);
            Assert.That(receipt.NeedsRefundReview, Is.EqualTo(includeCoins));
            Assert.That(data.Load(Skin), Is.Zero);
            Assert.That(data.Load(SaveKeys.Coins), Is.EqualTo(27));
            Assert.That(PurchaseRules.Replay(data, Flow, Hash).Reason, Is.EqualTo("order_refunded"));
            data = new PlayerData(data.Changes);
            data.Progress[Skin.Name] = 1;
            RefundReconciliation.Revoke(data, Flow, Hash);
            Assert.That(data.Load(Skin), Is.EqualTo(1));
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void RefundBeforeDeliveryClosesTheFlowWithoutCreatingProgress()
        {
            var data = Authorized();
            var receipt = RefundReconciliation.Revoke(data, Flow, Hash);
            Assert.That(receipt.Refunded, Is.True);
            Assert.That(data.LoadMap(SaveKeys.PurchaseAuthorizations(Flow)), Is.Empty);
            Assert.That(data.Changes.ContainsKey(SaveKeys.Progress.Name), Is.False);
        }
    }
}
