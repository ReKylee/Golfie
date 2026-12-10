using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Apis.AndroidPublisher.v3.Data;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.CloudSave.Model;

namespace Golfie.Cloud
{
    /// <summary>
    /// Durable operator queue for paid receipts whose entitlement cannot be safely determined.
    /// </summary>
    public sealed partial class PurchaseReviewQueue
    {
        private const string KindKey = "record_kind";
        private const string Kind = "google_purchase_review";
        private const string ReportKey = "record";
        private const string ReviewKey = "review";
        private readonly IGameApiClient _api;

        public PurchaseReviewQueue(IGameApiClient api) => _api = api;

        internal static async Task<string> EnqueueAsync(IGameApiClient api, IExecutionContext context, string playerId,
            ProductPurchaseV2 verifiedPurchase, string tokenHash, string reason, string catalogListingId = null,
            int rulesVersion = 0, CancellationToken cancellationToken = default)
        {
            var report = PurchaseReviewReport.FromGoogle(playerId, verifiedPurchase, tokenHash, reason,
                catalogListingId, rulesVersion, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            string customId = ReportId(tokenHash);
            var previous = await ReadReportAsync(api, context, customId, cancellationToken);
            if (previous != null)
            {
                report.Merge(previous);
                return customId;
            }
            // Review is deliberately separate: purchase redelivery cannot overwrite an operator's resolution.
            var body = new SetItemBatchBody(new List<SetItemBody>
            {
                new(KindKey, Kind), new(ReportKey, report)
            });
            await api.CloudSaveData.SetPrivateCustomItemBatchAsync(context, context.ServiceToken,
                context.ProjectId, customId, body, cancellationToken);
            return customId;
        }

        [CloudCodeFunction("ReadGooglePurchaseReviews", Access.Service)]
        public async Task<PurchaseReviewEntry[]> ReadReports([CloudCodeService] IExecutionContext context, int offset = 0)
        {
            if (!string.IsNullOrEmpty(context.PlayerId))
                throw new UnauthorizedAccessException("Purchase reviews require a service identity.");
            if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
            var query = new QueryIndexBody(new List<FieldFilter> { new(KindKey, Kind, FieldFilter.OpEnum.EQ) },
                new List<string> { ReportKey, ReviewKey }, offset, 50);
            var result = await _api.CloudSaveData.QueryPrivateCustomDataAsync(context, context.ServiceToken,
                context.ProjectId, query);
            return result.Data.Results.Select(row => DecodeEntry(row.Id.GetString(), row.Data)).ToArray();
        }

        internal static string ReportId(string tokenHash)
        {
            if (!PurchaseReviewReport.IsTokenHash(tokenHash))
                throw new ArgumentException("Invalid purchase token hash.", nameof(tokenHash));
            var digest = new byte[tokenHash.Length / 2];
            for (int index = 0; index < digest.Length; index++)
                digest[index] = byte.Parse(tokenHash.AsSpan(index * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return "iap_" + Convert.ToBase64String(digest).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static async Task<PurchaseReviewReport> ReadReportAsync(IGameApiClient api, IExecutionContext context,
            string customId, CancellationToken cancellationToken)
        {
            try
            {
                var result = await api.CloudSaveData.GetPrivateCustomItemsAsync(context, context.ServiceToken,
                    context.ProjectId, customId, new List<string> { ReportKey }, cancellationToken: cancellationToken);
                var item = result.Data.Results.SingleOrDefault(value => value.Key == ReportKey);
                return item == null ? null : DecodeReport(item.Value);
            }
            catch (ApiException error) when (error.Response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return null;
            }
        }
    }
}
