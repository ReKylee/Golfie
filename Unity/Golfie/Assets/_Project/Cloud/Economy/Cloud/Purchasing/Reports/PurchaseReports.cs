using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.CloudSave.Model;

namespace Golfie.Cloud
{
    /// <summary>
    /// Refunds and paid orders share one private index and the same operator decision format.
    /// </summary>
    internal static partial class PurchaseReports
    {
        internal const string KindKey = "record_kind";
        internal const string ReportKey = "record";
        internal const string ReviewKey = "review";

        internal static async Task<PurchaseReviewReport> FindAsync(IGameApiClient api,
            IExecutionContext context, string customId)
        {
            try
            {
                var result = await api.CloudSaveData.GetPrivateCustomItemsAsync(context, context.ServiceToken,
                    context.ProjectId, customId, new List<string> { ReportKey });
                return Read<PurchaseReviewReport>(result.Data.Results, ReportKey);
            }
            catch (ApiException error) when (error.Response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return default;
            }
        }

        internal static Task SaveAsync(IGameApiClient api, IExecutionContext context, string customId,
            PurchaseReviewReport report)
        {
            // Never overwrite the operator's review. The index entry and evidence commit together.
            var body = new SetItemBatchBody(new List<SetItemBody>
            {
                new(KindKey, PurchaseReviewQueue.Kind), new(ReportKey, report)
            });
            return api.CloudSaveData.SetPrivateCustomItemBatchAsync(context, context.ServiceToken,
                context.ProjectId, customId, body);
        }

        internal static async Task<List<QueryIndexResponseResultsInner>> PageAsync(IGameApiClient api,
            IExecutionContext context, string kind, int offset)
        {
            RequireService(context);
            if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
            var query = new QueryIndexBody(new List<FieldFilter> { new(KindKey, kind, FieldFilter.OpEnum.EQ) },
                new List<string> { ReportKey, ReviewKey }, offset, 50);
            var result = await api.CloudSaveData.QueryPrivateCustomDataAsync(context, context.ServiceToken,
                context.ProjectId, query);
            return result.Data.Results;
        }

        internal static void RequireService(IExecutionContext context)
        {
            if (!string.IsNullOrEmpty(context.PlayerId) || string.IsNullOrWhiteSpace(context.ServiceToken))
                throw new UnauthorizedAccessException("Purchase reports require a service identity.");
        }
    }

    public sealed class PurchaseReviewResolution
    {
        public string Resolution { get; set; }
        public string Note { get; set; }
        public long ReviewedAtMilliseconds { get; set; }
    }
}
