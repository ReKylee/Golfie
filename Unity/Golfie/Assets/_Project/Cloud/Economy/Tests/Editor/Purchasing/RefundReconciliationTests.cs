#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Google.Apis.AndroidPublisher.v3.Data;
using NUnit.Framework;

namespace GolfieEconomy.Tests
{
    [Category("Unit")]
    public sealed class RefundReconciliationTests
    {
        private const long Now = 1_800_000_000_000;

        private static VoidedPurchase Purchase(string token = "purchase-token", long voidedAt = Now - 1000) => new()
        {
            PurchaseToken = token,
            OrderId = "GPA.1234-5678-9012-34567",
            PurchaseTimeMillis = Now - 24 * 60 * 60 * 1000,
            VoidedTimeMillis = voidedAt,
            VoidedReason = 7,
            VoidedSource = 0
        };

        [Test]
        public void InterruptedPageDoesNotAdvanceAndRetryKeepsOneReportPerToken()
        {
            var checkpoint = new Golfie.Cloud.RefundCheckpoint().Begin(Now);
            var first = Purchase("first");
            var second = Purchase("second");
            var page = new VoidedPurchasesListResponse
            {
                VoidedPurchases = new[] { first, second },
                TokenPagination = new TokenPagination { NextPageToken = "next-page" }
            };
            var reports = new Dictionary<string, Golfie.Cloud.RefundReport>();
            bool interrupted = true;
            Task Store(VoidedPurchase purchase)
            {
                if (interrupted && purchase.PurchaseToken == "second") throw new IOException("Interrupted storage.");
                var report = Golfie.Cloud.RefundReport.FromGoogle(purchase, Now);
                reports.TryGetValue(report.TokenHash, out var previous);
                reports[report.TokenHash] = report.Merge(previous);
                return Task.CompletedTask;
            }

            Assert.ThrowsAsync<IOException>(async () => await checkpoint.PersistPageAsync(page, Store, Now));
            Assert.That(checkpoint.PageToken, Is.Null);
            Assert.That(checkpoint.CompletedThroughMilliseconds, Is.Zero);
            interrupted = false;
            var advanced = checkpoint.PersistPageAsync(page, Store, Now + 1000).GetAwaiter().GetResult();
            Assert.That(advanced.PageToken, Is.EqualTo("next-page"));
            Assert.That(reports.Count, Is.EqualTo(2));
            checkpoint.PersistPageAsync(page, Store, Now + 2000).GetAwaiter().GetResult();
            Assert.That(reports.Count, Is.EqualTo(2));
        }

        [Test]
        public async Task CompletionUsesTheQueryWindowAndPreservesAnOverlap()
        {
            var checkpoint = new Golfie.Cloud.RefundCheckpoint().Begin(Now);
            var oldActualVoid = Purchase(voidedAt: Now - 60L * 24 * 60 * 60 * 1000);
            var completed = await checkpoint.PersistPageAsync(new VoidedPurchasesListResponse
            {
                VoidedPurchases = new[] { oldActualVoid }
            }, _ => Task.CompletedTask, Now);
            Assert.That(completed.CompletedThroughMilliseconds, Is.EqualTo(Now - 60_000));
            Assert.That(completed.WindowEndMilliseconds, Is.Zero);
            var next = completed.Begin(Now + 15 * 60 * 1000);
            Assert.That(next.WindowStartMilliseconds, Is.EqualTo(completed.CompletedThroughMilliseconds - 60_000));
        }

        [Test]
        public void AScanCannotSilentlySkipAnExpiredCoverageWindow()
        {
            var stale = new Golfie.Cloud.RefundCheckpoint
            {
                CompletedThroughMilliseconds = Now - Golfie.Cloud.RefundCheckpoint.HistoryMilliseconds - 1
            };
            Assert.Throws<InvalidOperationException>(() => stale.Begin(Now));
        }

        [Test]
        public void RepeatedGooglePageTokenFailsBeforeWritingOrAdvancing()
        {
            var checkpoint = new Golfie.Cloud.RefundCheckpoint().Begin(Now) with { PageToken = "loop" };
            var page = new VoidedPurchasesListResponse { TokenPagination = new TokenPagination { NextPageToken = "loop" } };
            Assert.ThrowsAsync<InvalidDataException>(async () => await checkpoint.PersistPageAsync(page,
                _ => throw new AssertionException("An invalid page must not be persisted."), Now));
            Assert.That(checkpoint.PageToken, Is.EqualTo("loop"));
        }

        [Test]
        public void ReplayedRefundPreservesOriginalDiscoveryAndFulfillment()
        {
            var original = Golfie.Cloud.RefundReport.FromGoogle(Purchase(), Now) with
            {
                PlayerId = "player", Fulfilled = true, Match = "fulfilled"
            };
            var replay = Golfie.Cloud.RefundReport.FromGoogle(Purchase(), Now + 1000);
            Assert.That(replay.Merge(original), Is.SameAs(original));
            Assert.That(Golfie.Cloud.RefundReconciliation.ReportId(original.TokenHash),
                Is.EqualTo(Golfie.Cloud.RefundReconciliation.ReportId(replay.TokenHash)));
            Assert.That(Golfie.Cloud.RefundReconciliation.ReportId(original.TokenHash), Has.Length.LessThanOrEqualTo(64));
            Assert.That(original.TokenHash, Does.Not.Contain("purchase-token"));
        }

        [Test]
        public void AnUnmatchedReportCanBeCorrelatedAfterDelayedGrantOrIndexVisibility()
        {
            var original = Golfie.Cloud.RefundReport.FromGoogle(Purchase(), Now);
            var matched = Golfie.Cloud.RefundReport.FromGoogle(Purchase(), Now + 1000) with
            {
                PlayerId = "player", Fulfilled = true, Match = "fulfilled"
            };
            var updated = matched.Merge(original);
            Assert.That(updated.Fulfilled, Is.True);
            Assert.That(updated.FirstSeenMilliseconds, Is.EqualTo(Now));
            Assert.That(updated.PlayerId, Is.EqualTo("player"));
        }

        [Test]
        public void UnknownOrdersRemainActionableWithoutInventingAPlayerOrBalanceChange()
        {
            var report = Golfie.Cloud.RefundReport.FromGoogle(Purchase(), Now);
            Assert.That(report.PlayerId, Is.Null);
            Assert.That(report.Match, Is.EqualTo("unmatched_account"));
            Assert.That(report.OrderId, Is.EqualTo("GPA.1234-5678-9012-34567"));
            Assert.That(report.Fulfilled, Is.False);
        }

        [Test]
        public void InvalidRefundEvidenceNeverLooksLikeACompleteReport()
        {
            var invalid = Purchase();
            invalid.VoidedTimeMillis = null;
            Assert.Throws<InvalidDataException>(() => Golfie.Cloud.RefundReport.FromGoogle(invalid, Now));
        }
    }
}
