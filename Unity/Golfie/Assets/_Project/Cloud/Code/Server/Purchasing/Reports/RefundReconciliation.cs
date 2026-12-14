using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudSave.Model;

namespace Golfie.Cloud
{
    /// <summary>
    /// Reconciles Google Play cancellations and voided orders from the authenticated Pub/Sub bridge.
    /// Acknowledge the notification only after this function succeeds.
    /// </summary>
    public sealed class RefundReconciliation
    {
        private readonly IGameApiClient _api;
        private readonly GooglePlayServices _google;
        private readonly IPushClient _push;

        public RefundReconciliation(IGameApiClient api, GooglePlayServices google, IPushClient push)
        {
            _api = api;
            _google = google;
            _push = push;
        }

        [CloudCodeFunction("HandleGoogleCancellation", Access.Service)]
        public async Task HandleGoogleCancellation([CloudCodeService] IExecutionContext context, string purchaseToken)
        {
            PurchaseReports.RequireService(context);
            if (!GooglePlayVerification.IsToken(purchaseToken))
                throw new ArgumentException("Expected a Google Play purchase token.");

            var google = await _google.GetAsync(context);
            var order = await google.ReadPurchaseAsync(purchaseToken);
            // ONE_TIME_PRODUCT_CANCELED also covers revoked paid orders. Only the voided purchase
            // notification supplies the refund type required to reverse an entitlement.
            if (!google.IsCancelled(order) || order.PurchaseCompletionTimeDateTimeOffset != null) return;

            var player = await ResolvePlayerAsync(context, order.ObfuscatedExternalAccountId);
            if (player == null) return;
            var profile = order.ObfuscatedExternalProfileId;
            var data = await PlayerData.ReadAsync(_api, context, player,
                new[] { SaveKeys.PurchaseAuthorizations(profile).Name });
            if (!CancelDeferred(data, profile, RequestFingerprint.PurchaseToken(purchaseToken), order.ProductLineItem[0].ProductId))
                return;
            if (!await data.CommitAsync(_api, context, player))
                throw new InvalidOperationException("Checkout changed during cancellation. Redeliver the notification.");
        }

        internal static bool CancelDeferred(PlayerData data, string profile, string hash, string sku)
        {
            var flow = PurchaseCheckout.RequestId(profile);
            // Never erase an unbound checkout. A paid order can first reach us after its checkout expires.
            var key = SaveKeys.PurchaseAuthorizations(flow);
            var authorizations = data.LoadMap(key);
            var terms = PurchaseRules.FindAuthorization(authorizations, flow, profile);
            if (terms == null || terms.PendingTokenHash == null || terms.PendingTokenHash != hash || terms.USku != sku) return false;
            authorizations.Remove(flow);
            data.SetRecord(key, authorizations);
            data.SetRecord(SaveKeys.Revision, data.LoadRecord(SaveKeys.Revision));
            return true;
        }

        [CloudCodeFunction("HandleGoogleRefund", Access.Service)]
        public async Task HandleGoogleRefund([CloudCodeService] IExecutionContext context,
            string purchaseToken, string orderId, int productType, int refundType)
        {
            PurchaseReports.RequireService(context);
            const int oneTimeProduct = 2;
            const int fullRefund = 1;
            if (productType != oneTimeProduct || !GooglePlayVerification.IsToken(purchaseToken) ||
                orderId is not { Length: > 0 and <= 1024 })
                throw new ArgumentException("Expected a Google Play one-time purchase notification.");

            var google = await _google.GetAsync(context);
            var order = await google.ReadPurchaseAsync(purchaseToken);
            var hash = RequestFingerprint.PurchaseToken(purchaseToken);
            var profile = order?.ObfuscatedExternalProfileId;
            var account = order?.ObfuscatedExternalAccountId;
            string player = null;
            PurchaseReceipt receipt = null;
            if (refundType != fullRefund || order?.OrderId != orderId || !google.IsCancelled(order))
            {
                await Review("refund_evidence_incomplete");
                return;
            }

            player = await ResolvePlayerAsync(context, account);
            if (player == null)
            {
                await Review("refund_account_unresolved");
                return;
            }

            var data = await PlayerData.ReadAsync(_api, context, player, new[]
            {
                SaveKeys.PurchaseBucket(profile).Name, SaveKeys.PurchaseAuthorizations(profile).Name, SaveKeys.Progress.Name
            });
            receipt = Revoke(data, profile, hash, order.ProductLineItem[0].ProductId);
            if (receipt == null)
            {
                await Review("refund_receipt_unresolved");
                return;
            }
            if (data.Changes.Count > 0)
            {
                if (!await data.CommitAsync(_api, context, player))
                    throw new InvalidOperationException("Player progress changed during refund. Redeliver the notification.");
                await PlayerData.PushChangesAsync(_push, context, player);
            }
            // Replay after a lost response can finish the private report without revoking an item twice.
            if (receipt.NeedsRefundReview) await Review("refund_consumed_or_ambiguous");

            Task Review(string reason) => PurchaseReviewQueue.ReportRefundAsync(_api, context, new PurchaseReviewReport
            {
                TokenHash = hash, OrderId = orderId, ProfileId = profile, PlayerId = player,
                CatalogListingId = receipt?.CatalogListingId, RulesVersion = receipt?.RulesVersion,
                USku = order?.ProductLineItem is { Count: 1 } ? order.ProductLineItem[0]?.ProductId : null,
                Reason = reason, PurchasedAtMilliseconds = order?.PurchaseCompletionTimeDateTimeOffset?.ToUnixTimeMilliseconds() ?? 0,
                FirstSeenMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            });
        }

        private async Task<string> ResolvePlayerAsync(IExecutionContext context, string account)
        {
            var query = new QueryIndexBody(new List<FieldFilter>
            {
                new(SaveKeys.AccountId.Name, account, FieldFilter.OpEnum.EQ)
            }, new List<string>(), 0, 2);
            var players = await _api.CloudSaveData.QueryProtectedPlayerDataAsync(context, context.ServiceToken,
                context.ProjectId, query);
            if (players.Data.Results.Count != 1) return null;
            var id = players.Data.Results[0].Id.GetString();
            return RequestFingerprint.AccountId(context.ProjectId + "/" + context.EnvironmentId + "/" + id) == account
                ? id : null;
        }

        internal static PurchaseReceipt Revoke(PlayerData data, string profile, string hash, string sku)
        {
            var flow = PurchaseCheckout.RequestId(profile);
            var receiptKey = SaveKeys.PurchaseBucket(flow);
            var receipts = data.LoadMap(receiptKey);
            if (!receipts.TryGetValue(flow, out var receipt))
            {
                // A void can arrive between provider verification and a concurrent grant.
                // Invalidate that authorization under the same revision lock as fulfillment.
                var authorizationKey = SaveKeys.PurchaseAuthorizations(flow);
                var authorizations = data.LoadMap(authorizationKey);
                var terms = PurchaseRules.FindAuthorization(authorizations, flow, profile);
                if (terms == null || terms.USku != sku ||
                    terms.PendingTokenHash != null && terms.PendingTokenHash != hash) return null;

                receipt = new PurchaseReceipt
                {
                    TokenHash = hash, CatalogListingId = terms.CatalogListingId, RulesVersion = terms.RulesVersion
                };
                receipts.Add(flow, receipt);
                authorizations.Remove(flow);
                data.SetRecord(authorizationKey, authorizations);
            }
            if (receipt.TokenHash != hash) return null;
            if (receipt.Refunded) return receipt;

            foreach (var name in receipt.RevocableGrants)
            {
                var key = new SaveKey<int>(name);
                if (data.Load(key) == 1) data.Set(key, 0);
                else receipt.NeedsRefundReview = true;
            }
            receipt.Refunded = true;
            data.SetRecord(receiptKey, receipts);
            data.SetRecord(SaveKeys.Revision, checked(data.LoadRecord(SaveKeys.Revision) + 1));
            return receipt;
        }
    }
}
