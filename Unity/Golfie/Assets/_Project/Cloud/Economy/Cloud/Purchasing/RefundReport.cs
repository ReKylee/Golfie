using System;
using System.IO;
using System.Linq;
using Golfie.Contracts;
using Google.Apis.AndroidPublisher.v3.Data;

namespace Golfie.Cloud
{
    public sealed record RefundReport
    {
        public string TokenHash { get; init; }
        public string OrderId { get; init; }
        public long VoidedAtMilliseconds { get; init; }
        public long PurchasedAtMilliseconds { get; init; }
        public int Reason { get; init; }
        public int Source { get; init; }
        public int? VoidedQuantity { get; init; }
        public string PlayerId { get; init; }
        public string ProfileId { get; init; }
        public string CatalogListingId { get; init; }
        public int RulesVersion { get; init; }
        public string USku { get; init; }
        public bool Fulfilled { get; init; }
        public string Match { get; init; }
        public long FirstSeenMilliseconds { get; init; }

        internal static RefundReport FromGoogle(VoidedPurchase purchase, long now)
        {
            if (purchase?.PurchaseToken is not { Length: > 0 and <= 16_384 } ||
                purchase.PurchaseToken.Any(c => c is < '!' or > '~') ||
                purchase.VoidedTimeMillis is null or < 0 || purchase.PurchaseTimeMillis is null or < 0 ||
                string.IsNullOrEmpty(purchase.OrderId))
                throw new InvalidDataException("Google returned an invalid voided order.");
            return new RefundReport
            {
                TokenHash = RequestFingerprint.PurchaseToken(purchase.PurchaseToken),
                OrderId = purchase.OrderId,
                VoidedAtMilliseconds = purchase.VoidedTimeMillis.Value,
                PurchasedAtMilliseconds = purchase.PurchaseTimeMillis.Value,
                Reason = purchase.VoidedReason ?? -1,
                Source = purchase.VoidedSource ?? -1,
                VoidedQuantity = purchase.VoidedQuantity,
                Match = "unmatched_account",
                FirstSeenMilliseconds = now
            };
        }

        internal RefundReport Merge(RefundReport previous)
        {
            if (previous == null) return this;
            if (previous.TokenHash != TokenHash || previous.OrderId != OrderId)
                throw new InvalidDataException("The refund record belongs to another order.");
            if (previous.Fulfilled && !Fulfilled) return previous;
            return this with
            {
                VoidedAtMilliseconds = Math.Max(previous.VoidedAtMilliseconds, VoidedAtMilliseconds),
                FirstSeenMilliseconds = Math.Min(previous.FirstSeenMilliseconds, FirstSeenMilliseconds)
            };
        }
    }

    public sealed class RefundReportEntry
    {
        public string CustomId { get; set; }
        public RefundReport Report { get; set; }
        public RefundReview Review { get; set; }
    }

    public sealed class RefundReview
    {
        public string Resolution { get; set; }
        public string Note { get; set; }
        public long ReviewedAtMilliseconds { get; set; }
    }

    public sealed class RefundSweepResult
    {
        public int Processed { get; set; }
        public bool MorePages { get; set; }
        public long CompletedThroughMilliseconds { get; set; }
        public long LastCompletedMilliseconds { get; set; }
    }
}
