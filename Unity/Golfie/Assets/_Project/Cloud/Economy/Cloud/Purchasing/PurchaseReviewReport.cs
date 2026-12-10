using System;
using System.IO;
using System.Linq;
using Google.Apis.AndroidPublisher.v3.Data;

namespace Golfie.Cloud
{
    public sealed record PurchaseReviewReport
    {
        public string TokenHash { get; init; }
        public string OrderId { get; init; }
        public string PlayerId { get; init; }
        public string ProfileId { get; init; }
        public string CatalogListingId { get; init; }
        public int RulesVersion { get; init; }
        public string USku { get; init; }
        public string Reason { get; init; }
        public long PurchasedAtMilliseconds { get; init; }
        public long FirstSeenMilliseconds { get; init; }

        internal static PurchaseReviewReport FromGoogle(string playerId, ProductPurchaseV2 purchase,
            string tokenHash, string reason, string catalogListingId, int rulesVersion, long now)
        {
            if (string.IsNullOrWhiteSpace(playerId) || !IsTokenHash(tokenHash) ||
                reason is not { Length: > 0 and <= 128 } || rulesVersion < 0 || now < 0 ||
                purchase?.PurchaseStateContext?.PurchaseState != "PURCHASED" ||
                purchase.OrderId is not { Length: > 0 and <= 1024 } ||
                !Guid.TryParseExact(purchase.ObfuscatedExternalProfileId, "N", out _) ||
                purchase.PurchaseCompletionTimeDateTimeOffset is not { } completed ||
                purchase.ProductLineItem is not { Count: 1 } ||
                string.IsNullOrWhiteSpace(purchase.ProductLineItem[0]?.ProductId))
                throw new InvalidDataException("A purchase review requires a verified paid Google order.");

            return new PurchaseReviewReport
            {
                TokenHash = tokenHash, OrderId = purchase.OrderId, PlayerId = playerId,
                ProfileId = purchase.ObfuscatedExternalProfileId, CatalogListingId = catalogListingId,
                RulesVersion = rulesVersion, USku = purchase.ProductLineItem[0].ProductId, Reason = reason,
                PurchasedAtMilliseconds = completed.ToUnixTimeMilliseconds(), FirstSeenMilliseconds = now
            };
        }

        internal static bool IsTokenHash(string value) => value is { Length: 64 } &&
            value.All(character => character is >= '0' and <= '9' or >= 'A' and <= 'F');

        internal PurchaseReviewReport Merge(PurchaseReviewReport previous)
        {
            if (previous == null) return this;
            if (previous.TokenHash != TokenHash || previous.OrderId != OrderId ||
                previous.PlayerId != PlayerId || previous.ProfileId != ProfileId || previous.USku != USku)
                throw new InvalidDataException("The purchase review belongs to another order.");
            // Retries preserve the original evidence and do not generate another operator task.
            return previous;
        }
    }

    public sealed class PurchaseReviewEntry
    {
        public string CustomId { get; set; }
        public PurchaseReviewReport Report { get; set; }
        public PurchaseReviewResolution Review { get; set; }
    }

    public sealed class PurchaseReviewResolution
    {
        public string Resolution { get; set; }
        public string Note { get; set; }
        public long ReviewedAtMilliseconds { get; set; }
    }
}
