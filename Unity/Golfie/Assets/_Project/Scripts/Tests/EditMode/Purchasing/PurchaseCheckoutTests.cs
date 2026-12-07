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
                ExpectedRulesVersion = 1,
                CatalogListingId = "coin_bundle_small",
                USku = "com.theclub.golfie.coin.bundle.small"
            };
            _checkout = new PurchaseCheckout
            {
                Id = _request.RequestId,
                ExpiresAt = Now + 300,
                AccountId = "current-player-hash",
                CatalogListingId = _request.CatalogListingId,
                USku = _request.USku
            };
        }

        [Test]
        public void CheckoutRequiresBothIdentifiersAndTheCurrentAccount()
        {
            Assert.That(UnityIapService.ValidCheckout(_checkout, _request, "current-player-hash", Now), Is.True);
            Assert.That(UnityIapService.ValidCheckout(_checkout, _request, "other-player-hash", Now), Is.False);
            _checkout.CatalogListingId = "coin_bundle_small_sale";
            Assert.That(UnityIapService.ValidCheckout(_checkout, _request, "current-player-hash", Now), Is.False);
            _checkout.CatalogListingId = _request.CatalogListingId;
            _checkout.USku = "com.theclub.golfie.coin.bundle.medium";
            Assert.That(UnityIapService.ValidCheckout(_checkout, _request, "current-player-hash", Now), Is.False);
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
            _checkout.Id = Guid.NewGuid().ToString("N");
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
            Assert.Throws<InvalidOperationException>(() => new PlayIntegrity(0).RequestAsync(new string('a', 43)));
        }
    }
}
