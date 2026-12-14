using System;
using System.Linq;
using System.Threading.Tasks;
using Google.Apis.AndroidPublisher.v3.Data;
using Microsoft.Extensions.Logging;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;

namespace Golfie.Cloud
{
    /// <summary>
    /// Durable operator queue for paid receipts whose entitlement cannot be safely determined.
    /// </summary>
    public sealed class PurchaseReviewQueue
    {
        internal const string Kind = "google_purchase_review";
        private const string RefundPrefix = "refund_";
        private readonly IGameApiClient _api;
        private readonly ILogger<PurchaseReviewQueue> _logger;

        public PurchaseReviewQueue(IGameApiClient api, ILogger<PurchaseReviewQueue> logger)
        {
            _api = api;
            _logger = logger;
        }

        internal static async Task<string> EnqueueAsync(IGameApiClient api, IExecutionContext context, string playerId,
            ProductPurchaseV2 verifiedPurchase, string tokenHash, string reason, string catalogListingId = null,
            string rulesVersion = null)
        {
            var report = PurchaseReviewReport.FromGoogle(playerId, verifiedPurchase, tokenHash, reason,
                catalogListingId, rulesVersion, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            string customId = "iap_" + tokenHash;
            await PublishAsync(api, context, customId, report);
            return customId;
        }

        internal static Task ReportRefundAsync(IGameApiClient api, IExecutionContext context, PurchaseReviewReport report) =>
            PublishAsync(api, context, RefundPrefix + report.TokenHash, report);

        private static async Task PublishAsync(IGameApiClient api, IExecutionContext context, string customId,
            PurchaseReviewReport report)
        {
            var previous = await PurchaseReports.FindAsync(api, context, customId);
            if (previous == null) await PurchaseReports.SaveAsync(api, context, customId, report);
            else report.RequireSameOrder(previous);
        }

        [CloudCodeFunction("NotifyGooglePurchaseReview", Access.Service)]
        public void NotifyGooglePurchaseReview(string id)
        {
            // Triggers can redeliver. The private queue owns the evidence and the operator's decision.
            var issue = id.StartsWith(RefundPrefix, StringComparison.Ordinal) ? "refund" : "fulfillment";
            _logger.LogError("Google Play {Issue} requires operator review. Find {ReviewId} in ReadGooglePurchaseReviews.",
                issue, id);
        }

        [CloudCodeFunction("ReadGooglePurchaseReviews", Access.Service)]
        public async Task<PurchaseReviewEntry[]> ReadReports([CloudCodeService] IExecutionContext context, int offset = 0)
        {
            var rows = await PurchaseReports.PageAsync(_api, context, Kind, offset);
            return rows.Select(row => new PurchaseReviewEntry
            {
                CustomId = row.Id.GetString(),
                Report = PurchaseReports.Read<PurchaseReviewReport>(row.Data, PurchaseReports.ReportKey),
                Review = PurchaseReports.Read<PurchaseReviewResolution>(row.Data, PurchaseReports.ReviewKey)
            }).ToArray();
        }
    }
}
