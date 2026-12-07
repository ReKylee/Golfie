#nullable enable
using System.Threading;
using System.Threading.Tasks;
using Google.Apis.AndroidPublisher.v3.Data;

namespace Golfie.Cloud
{
    public sealed partial class GooglePlayVerification
    {
        internal const int RefundPageSize = 10;

        internal Task<VoidedPurchasesListResponse> ReadVoidedPageAsync(RefundCheckpoint checkpoint,
            CancellationToken cancellationToken)
        {
            var request = _publisher.Purchases.Voidedpurchases.List(_policy.PackageName);
            request.Type = 0;
            request.MaxResults = RefundPageSize;
            request.IncludeQuantityBasedPartialRefund = true;
            if (string.IsNullOrEmpty(checkpoint.PageToken))
            {
                if (checkpoint.WindowStartMilliseconds > 0) request.StartTime = checkpoint.WindowStartMilliseconds;
                request.EndTime = checkpoint.WindowEndMilliseconds;
            }
            else request.Token = checkpoint.PageToken;
            return request.ExecuteAsync(cancellationToken);
        }
    }
}
