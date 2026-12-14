#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Golfie.Contracts;
using Google.Apis.AndroidPublisher.v3.Data;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [Category("Unit")]
    public sealed class PurchaseReviewTests
    {
        private const string Profile = "f344eb7df0ad4b2699e32a7def39e0c6";
        private const string Sku = "com.theclub.golfie.coins.small";
        private static readonly string Hash = RequestFingerprint.PurchaseToken("google-purchase-token");
        private const long Now = 1_800_000_000_000;

        private static ProductPurchaseV2 Purchase() => new()
        {
            OrderId = "GPA.1234-5678-9012-34567",
            PurchaseStateContext = new PurchaseStateContext { PurchaseState = "PURCHASED" },
            PurchaseCompletionTimeDateTimeOffset = DateTimeOffset.FromUnixTimeMilliseconds(Now),
            ObfuscatedExternalProfileId = Profile,
            ProductLineItem = new List<ProductLineItem> { new() { ProductId = Sku } }
        };

        private static PurchaseReviewReport Report() => PurchaseReviewReport.FromGoogle(
            "player-a", Purchase(), Hash, "authorization_expired", "coins_small", EconomyRulesTests.Selection, Now);

        [Test]
        public void RealPurchaseFingerprintProducesAStableCloudSaveIdAndCompleteReview()
        {
            var report = Report();
            Assert.That(Hash, Has.Length.EqualTo(43));
            Assert.That(Hash.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_'), Is.True);
            Assert.That(report.TokenHash, Is.EqualTo(Hash));
            Assert.That(report.ProfileId, Is.EqualTo(Profile));
            Assert.That(report.CatalogListingId, Is.EqualTo("coins_small"));
            Assert.That(report.RulesVersion, Is.EqualTo(EconomyRulesTests.Selection));
            Assert.That(report.PurchasedAtMilliseconds, Is.EqualTo(Now));
        }

        [Test]
        public void PaidRedeliveryPreservesOriginalEvidenceAndOperatorTask()
        {
            var original = Report();
            var redelivery = original with
            {
                Reason = "configuration_unavailable",
                CatalogListingId = null,
                RulesVersion = null,
                FirstSeenMilliseconds = Now + 60_000
            };
            Assert.DoesNotThrow(() => redelivery.RequireSameOrder(original));
        }

        [TestCase("token")]
        [TestCase("order")]
        [TestCase("player")]
        [TestCase("flow")]
        [TestCase("product")]
        public void AnotherReceiptCannotOverwriteTheReview(string changed)
        {
            var original = Report();
            var conflict = changed switch
            {
                "token" => original with { TokenHash = RequestFingerprint.PurchaseToken("another-token") },
                "order" => original with { OrderId = "GPA.another-order" },
                "player" => original with { PlayerId = "player-b" },
                "flow" => original with { ProfileId = Guid.NewGuid().ToString("N") },
                "product" => original with { USku = "com.theclub.golfie.coins.large" },
                _ => throw new ArgumentException(nameof(changed))
            };
            Assert.Throws<InvalidDataException>(() => conflict.RequireSameOrder(original));
        }
    }
}
