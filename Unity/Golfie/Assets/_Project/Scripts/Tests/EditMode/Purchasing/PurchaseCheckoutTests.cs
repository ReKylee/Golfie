using System;
using Golfie.Contracts;
using Golfie.Purchasing;
using NUnit.Framework;

namespace Golfie.Economy.Tests
{
    [Category("Unit")]
    public sealed class PurchaseCheckoutTests
    {
        private const long Now = 1_800_000_000;
        private PreparePurchaseRequest _request;
        private PurchaseCheckout _checkout;

        [SetUp]
        public void Prepare()
        {
            _request = new PreparePurchaseRequest
            {
                RequestId = Guid.NewGuid().ToString("N"),
                ExpectedRulesVersion = "golfie_shop_core_shop_v4",
                CatalogListingId = "coin_bundle_small",
                USku = "com.theclub.golfie.coin.bundle.small"
            };
            _checkout = new PurchaseCheckout
            {
                Status = CheckoutStatus.Authorized,
                Id = _request.RequestId + Guid.NewGuid().ToString("N"),
                ExpiresAt = Now + 300,
                AccountId = "current-player-hash",
                CatalogListingId = _request.CatalogListingId,
                USku = _request.USku
            };
        }

        [TestCase("current-player-hash", "coin_bundle_small", "com.theclub.golfie.coin.bundle.small", true)]
        [TestCase("other-player-hash", "coin_bundle_small", "com.theclub.golfie.coin.bundle.small", false)]
        [TestCase("current-player-hash", "coin_bundle_small_sale", "com.theclub.golfie.coin.bundle.small", false)]
        [TestCase("current-player-hash", "coin_bundle_small", "com.theclub.golfie.coin.bundle.medium", false)]
        public void CheckoutRequiresBothIdentifiersAndTheCurrentAccount(string account, string listing, string sku, bool valid)
        {
            _checkout.CatalogListingId = listing;
            _checkout.USku = sku;
            Assert.That(UnityIapService.ValidCheckout(_checkout, _request, account, Now), Is.EqualTo(valid));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("invalid")]
        [TestCase("f344eb7d-f0ad-4b26-99e3-2a7def39e0c6")]
        public void InvalidCheckoutCannotStartNativePayment(string checkoutId)
        {
            _checkout.Id = checkoutId;
            Assert.That(UnityIapService.ValidCheckout(_checkout, _request, "current-player-hash", Now), Is.False);
        }

        [Test]
        public void AnEarlierAuthorizationCannotStartTheCurrentStoreFlow()
        {
            _checkout.Id = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
            Assert.That(UnityIapService.ValidCheckout(_checkout, _request, "current-player-hash", Now), Is.False);
        }

        [TestCase(Now - 1)]
        [TestCase(Now)]
        public void ExpiredAuthorizationCannotOpenNativePayment(long expiresAt)
        {
            _checkout.ExpiresAt = expiresAt;
            Assert.That(UnityIapService.ValidCheckout(_checkout, _request, "current-player-hash", Now), Is.False);
        }

        [Test]
        public void CheckoutRequiresAKnownServerClock()
        {
            Assert.That(UnityIapService.ValidCheckout(_checkout, _request, "current-player-hash", 0), Is.False);
        }

        [Test]
        public void EditorCannotSubstituteAnIntegrityProof()
        {
            var integrity = new PlayIntegrity(1234);
            Assert.Throws<PlatformNotSupportedException>(() => integrity.RequestAsync(new string('a', 43)));
        }

        [Test]
        public void IntegrityRequiresAConfiguredProjectNumber()
        {
            Assert.Throws<InvalidOperationException>(() => new PlayIntegrity(0).RequestAsync(new string('a', 43)));
        }
    }
}
