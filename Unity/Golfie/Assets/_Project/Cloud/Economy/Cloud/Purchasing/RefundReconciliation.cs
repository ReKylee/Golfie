using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text;
using Golfie.Contracts;
using Golfie.Save;
using Google.Apis.AndroidPublisher.v3.Data;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.CloudSave.Model;

namespace Golfie.Cloud
{
    /// <summary>
    /// Service-only refund reporting. Reports never alter player grants or balances.
    /// </summary>
    public sealed partial class RefundReconciliation
    {
        private const string CursorId = "google_purchase_reconciliation";
        private const string CursorKey = "checkpoint";
        private const string KindKey = "record_kind";
        private const string Kind = "google_refund";
        private const string ReportKey = "record";
        private const string ReviewKey = "review";
        private readonly IGameApiClient _api;
        private readonly GooglePlayServices _google;

        public RefundReconciliation(IGameApiClient api, GooglePlayServices google)
        {
            _api = api;
            _google = google;
        }

        [CloudCodeFunction("ReconcileGooglePurchases", Access.Service)]
        public async Task<RefundSweepResult> Reconcile([CloudCodeService] IExecutionContext context)
        {
            RequireService(context);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var cancellation = timeout.Token;
            var stored = await ReadItemAsync(context, CursorId, CursorKey, cancellation);
            var original = stored == null ? new RefundCheckpoint() : Decode<RefundCheckpoint>(stored.Value);
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var checkpoint = original.Begin(now);
            if (checkpoint.WindowEndMilliseconds == 0) return Summary(checkpoint, 0);
            string writeLock = stored?.WriteLock;
            if (!ReferenceEquals(original, checkpoint))
            {
                var initialized = await _api.CloudSaveData.SetPrivateCustomItemAsync(context, context.ServiceToken,
                    context.ProjectId, CursorId, new SetItemBody(CursorKey, checkpoint, writeLock), cancellation);
                writeLock = initialized.Data.WriteLock;
            }

            var google = await _google.GetAsync(context);
            var page = await google.ReadVoidedPageAsync(checkpoint, cancellation);
            var advanced = await checkpoint.PersistPageAsync(page,
                purchase => StoreReportAsync(context, google, purchase, now, cancellation), now);
            // A crash before this write replays the same page and upserts the same deterministic records.
            await _api.CloudSaveData.SetPrivateCustomItemAsync(context, context.ServiceToken, context.ProjectId,
                CursorId, new SetItemBody(CursorKey, advanced, writeLock), cancellation);
            return Summary(advanced, page.VoidedPurchases?.Count ?? 0);
        }

        [CloudCodeFunction("ReadGoogleRefunds", Access.Service)]
        public async Task<RefundReportEntry[]> ReadReports([CloudCodeService] IExecutionContext context, int offset = 0)
        {
            RequireService(context);
            if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset));
            var query = new QueryIndexBody(new List<FieldFilter> { new(KindKey, Kind, FieldFilter.OpEnum.EQ) },
                new List<string> { ReportKey, ReviewKey }, offset, 50);
            var result = await _api.CloudSaveData.QueryPrivateCustomDataAsync(context, context.ServiceToken, context.ProjectId, query);
            return result.Data.Results.Select(row => new RefundReportEntry
            {
                CustomId = row.Id.GetString(),
                Report = Read<RefundReport>(row.Data, ReportKey),
                Review = Read<RefundReview>(row.Data, ReviewKey)
            }).ToArray();
        }

        private async Task StoreReportAsync(IExecutionContext context, GooglePlayVerification google,
            VoidedPurchase purchase, long now, CancellationToken cancellation)
        {
            var report = RefundReport.FromGoogle(purchase, now);
            string customId = ReportId(report.TokenHash);
            var stored = await ReadItemAsync(context, customId, ReportKey, cancellation);
            var previous = stored == null ? null : Decode<RefundReport>(stored.Value);
            if (previous?.Fulfilled == true && previous.VoidedAtMilliseconds >= report.VoidedAtMilliseconds) return;

            var order = await google.ReadPurchaseAsync(purchase.PurchaseToken, cancellation);
            if (order == null) report = report with { Match = "purchase_unavailable" };
            else
            {
                if (order.OrderId != purchase.OrderId)
                    throw new InvalidDataException("Google returned another order for the voided token.");
                bool validProfile = Guid.TryParseExact(order.ObfuscatedExternalProfileId, "N", out _);
                report = report with
                {
                    ProfileId = validProfile ? order.ObfuscatedExternalProfileId : null,
                    USku = order.ProductLineItem is { Count: 1 } ? order.ProductLineItem[0].ProductId : null,
                    Match = validProfile ? report.Match : "invalid_purchase_profile"
                };
                if (validProfile && !string.IsNullOrEmpty(order.ObfuscatedExternalAccountId))
                {
                    var query = new QueryIndexBody(new List<FieldFilter>
                    {
                        new(SaveKeys.AccountId.Name, order.ObfuscatedExternalAccountId, FieldFilter.OpEnum.EQ)
                    }, new List<string> { SaveKeys.AccountId.Name }, 0, 2);
                    var players = await _api.CloudSaveData.QueryProtectedPlayerDataAsync(context, context.ServiceToken,
                        context.ProjectId, query, cancellation);
                    if (players.Data.Results.Count > 1) throw new InvalidDataException("The purchase account index is ambiguous.");
                    if (players.Data.Results.Count == 1)
                    {
                        string player = players.Data.Results[0].Id.GetString();
                        if (RequestFingerprint.AccountId(context.ProjectId + "/" + context.EnvironmentId + "/" + player) !=
                            order.ObfuscatedExternalAccountId)
                            throw new InvalidDataException("The purchase account index has an invalid binding.");
                        var bucket = SaveKeys.PurchaseBucket(report.TokenHash);
                        var state = await PlayerData.ReadAsync(_api, context, player, new[] { bucket.Name });
                        bool fulfilled = state.LoadMap(bucket).TryGetValue(report.TokenHash, out var receipt);
                        if (fulfilled && receipt.ProfileId != report.ProfileId)
                            throw new InvalidDataException("The granted purchase belongs to another store flow.");
                        report = report with
                        {
                            PlayerId = player,
                            CatalogListingId = receipt?.CatalogListingId,
                            RulesVersion = receipt?.RulesVersion ?? 0,
                            Fulfilled = fulfilled,
                            Match = fulfilled ? "fulfilled" : "not_fulfilled"
                        };
                    }
                }
            }
            report = report.Merge(previous);
            // Review is a separate admin-owned key, so retries never overwrite an operator's decision.
            var body = new SetItemBatchBody(new List<SetItemBody>
            {
                new(KindKey, Kind), new(ReportKey, report, stored?.WriteLock)
            });
            await _api.CloudSaveData.SetPrivateCustomItemBatchAsync(context, context.ServiceToken,
                context.ProjectId, customId, body, cancellation);
        }

        internal static string ReportId(string tokenHash)
        {
            using var sha = SHA256.Create();
            return "refund_" + Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes("google-refund:" + tokenHash)))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private async Task<Item> ReadItemAsync(IExecutionContext context, string customId, string key,
            CancellationToken cancellation)
        {
            try
            {
                var result = await _api.CloudSaveData.GetPrivateCustomItemsAsync(context, context.ServiceToken,
                    context.ProjectId, customId, new List<string> { key }, cancellationToken: cancellation);
                return result.Data.Results.SingleOrDefault(item => item.Key == key);
            }
            catch (ApiException error) when (error.Response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return null;
            }
        }

        private static void RequireService(IExecutionContext context)
        {
            if (!string.IsNullOrEmpty(context.PlayerId))
                throw new UnauthorizedAccessException("Refund reports require a service identity.");
        }

        private static RefundSweepResult Summary(RefundCheckpoint checkpoint, int processed) => new()
        {
            Processed = processed,
            MorePages = !string.IsNullOrEmpty(checkpoint.PageToken),
            CompletedThroughMilliseconds = checkpoint.CompletedThroughMilliseconds,
            LastCompletedMilliseconds = checkpoint.LastCompletedMilliseconds
        };
    }
}
