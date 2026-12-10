using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Google.Apis.AndroidPublisher.v3.Data;

namespace Golfie.Cloud
{
    /// <summary>
    /// A durable Google page cursor. A page advances only after every report has been stored.
    /// </summary>
    internal sealed record RefundCheckpoint
    {
        internal const long HistoryMilliseconds = 30L * 24 * 60 * 60 * 1000;
        private const long OverlapMilliseconds = 60_000;
        public long CompletedThroughMilliseconds { get; init; }
        public long WindowStartMilliseconds { get; init; }
        public long WindowEndMilliseconds { get; init; }
        public string PageToken { get; init; }
        public long LastCompletedMilliseconds { get; init; }

        internal RefundCheckpoint Begin(long now)
        {
            if (WindowEndMilliseconds > 0)
            {
                if (WindowEndMilliseconds < now - HistoryMilliseconds)
                    throw new InvalidOperationException("Refund scan exceeded Google's retention window. Review the coverage gap.");
                return this;
            }
            if (CompletedThroughMilliseconds > 0 && CompletedThroughMilliseconds < now - HistoryMilliseconds + OverlapMilliseconds)
                throw new InvalidOperationException("Refund reconciliation missed Google's retention window. Review the coverage gap.");
            long end = now - OverlapMilliseconds;
            if (end <= CompletedThroughMilliseconds) return this;
            return this with
            {
                // Zero asks Google for its full available history on the initial scan.
                WindowStartMilliseconds = Math.Max(0, CompletedThroughMilliseconds - OverlapMilliseconds),
                WindowEndMilliseconds = end,
                PageToken = null
            };
        }

        internal async Task<RefundCheckpoint> PersistPageAsync(VoidedPurchasesListResponse page,
            Func<VoidedPurchase, Task> persistReport, long now)
        {
            if (WindowEndMilliseconds <= 0 || page == null || page.VoidedPurchases?.Count > GooglePlayVerification.RefundPageSize)
                throw new InvalidDataException("Invalid Google refund page.");
            string next = page.TokenPagination?.NextPageToken;
            if (next is { Length: > 4096 } || !string.IsNullOrEmpty(next) && next == PageToken)
                throw new InvalidDataException("Google refund pagination did not advance.");

            // Concurrent writes are independent, each addressed by the token's digest. Any failure retains this cursor.
            await Task.WhenAll((page.VoidedPurchases ?? Array.Empty<VoidedPurchase>()).Select(persistReport));
            return string.IsNullOrEmpty(next)
                ? this with
                {
                    CompletedThroughMilliseconds = WindowEndMilliseconds,
                    WindowStartMilliseconds = 0,
                    WindowEndMilliseconds = 0,
                    PageToken = null,
                    LastCompletedMilliseconds = now
                }
                : this with { PageToken = next };
        }
    }
}
