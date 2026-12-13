using System;
using System.IO;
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
        public string RulesVersion { get; init; }
        public string USku { get; init; }
        public string Reason { get; init; }
        public long PurchasedAtMilliseconds { get; init; }
        public long FirstSeenMilliseconds { get; init; }

        internal static PurchaseReviewReport FromGoogle(string playerId, ProductPurchaseV2 purchase,
            string tokenHash, string reason, string catalogListingId, string rulesVersion, long now)
        {
            // The provider result passed the account, flow and payment checks in GooglePlayVerification.
            return new PurchaseReviewReport
            {
                TokenHash = tokenHash, OrderId = purchase.OrderId, PlayerId = playerId,
                ProfileId = purchase.ObfuscatedExternalProfileId, CatalogListingId = catalogListingId,
                RulesVersion = rulesVersion, USku = purchase.ProductLineItem[0].ProductId, Reason = reason,
                PurchasedAtMilliseconds = purchase.PurchaseCompletionTimeDateTimeOffset.Value.ToUnixTimeMilliseconds(), FirstSeenMilliseconds = now
            };
        }

        internal void RequireSameOrder(PurchaseReviewReport previous)
        {
            if (previous.TokenHash != TokenHash || previous.OrderId != OrderId ||
                Conflict(previous.PlayerId, PlayerId) || Conflict(previous.ProfileId, ProfileId) || Conflict(previous.USku, USku))
                throw new InvalidDataException("The purchase review belongs to another order.");

            // An earlier refund alert can precede provider metadata. Do not lose that original evidence.
            static bool Conflict(string first, string next) => first != null && next != null && first != next;
        }
    }

    public sealed class PurchaseReviewEntry
    {
        public string CustomId { get; set; }
        public PurchaseReviewReport Report { get; set; }
        public PurchaseReviewResolution Review { get; set; }
    }
}
