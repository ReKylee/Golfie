using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using static Golfie.Cloud.PurchaseRules;

namespace Golfie.Cloud
{
    public sealed partial class PlayerEconomy
    {
        [CloudCodeFunction("PreparePurchase", Access.Player)]
        public async Task<PurchaseCheckout> PreparePurchase([CloudCodeService] IExecutionContext context,
            [CloudCodeService] IGameApiClient api, [CloudCodeService] RulesResolver resolver,
            [CloudCodeService] GooglePlayServices google, PreparePurchaseRequest request)
        {
            var (player, profile) = Player(context);
            if (request == null || request.ExpectedRulesVersion is not { Length: > 0 and <= 257 } ||
                request.RequestId is not { Length: 32 } || !Guid.TryParseExact(request.RequestId, "N", out _) ||
                !EconomyDefinition.ValidId(request.CatalogListingId) || !EconomyDefinition.ValidSku(request.USku))
                throw new ArgumentException("Invalid purchase request.");
            if (!await VerifyRequestAsync(RequestFingerprint.RequiresIntegrity(context.EnvironmentId), request.IntegrityToken,
                async () => await (await google.GetAsync(context)).VerifyIntegrityAsync(
                    RequestFingerprint.Checkout(profile, request), request.IntegrityToken)))
                throw new UnauthorizedAccessException("Google Play integrity verification failed.");

            var authorizationKey = SaveKeys.PurchaseAuthorizations(request.RequestId);
            var data = await PlayerData.ReadAsync(api, context, player, new[]
            {
                authorizationKey.Name, SaveKeys.PurchaseBucket(request.RequestId).Name,
                SaveKeys.Progress.Name, SaveKeys.Attempt.Name
            });
            if (data.RevisionLock == null) throw new InvalidOperationException("Open a session before purchasing.");

            string accountId = RequestFingerprint.AccountId(profile);
            if (data.LoadMap(authorizationKey).TryGetValue(request.RequestId, out var prior))
                return Resume(prior, request, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), accountId);

            var active = await resolver.ActiveAsync(context);
            long deadline = EconomyResources.OfferDeadline(active.Rules.Definition, active.Deadlines, request.CatalogListingId);
            var checkout = Prepare(data, active.Rules, request, DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                accountId, deadline, active.Assignment.AssignmentId, active.Assignment.ConfigAssignmentHash);
            if (checkout.Status != CheckoutStatus.Authorized) return checkout;
            if (!await data.CommitAsync(api, context, player))
                throw new InvalidOperationException("The account changed. Retry the same purchase request.");
            return checkout;
        }

        [CloudCodeFunction("RedeemPurchase", Access.Player)]
        public async Task<PurchaseResult> RedeemPurchase([CloudCodeService] IExecutionContext context,
            [CloudCodeService] IGameApiClient api, [CloudCodeService] GooglePlayServices google,
            RedeemPurchaseRequest request)
        {
            var (player, profile) = Player(context);
            if (request == null || !PurchaseCheckout.ValidId(request.ProfileId) ||
                !GooglePlayVerification.IsToken(request.PurchaseToken))
                return Reject("request_invalid");
            string flow = PurchaseCheckout.RequestId(request.ProfileId);
            string hash = RequestFingerprint.PurchaseToken(request.PurchaseToken);
            var authorizationKey = SaveKeys.PurchaseAuthorizations(flow);
            var data = await PlayerData.ReadAsync(api, context, player, new[]
            {
                SaveKeys.PurchaseBucket(flow).Name, authorizationKey.Name,
                SaveKeys.Progress.Name, AdvertisementLedger.Key.Name
            });
            if (data.RevisionLock == null) return Reject("open_session_required");
            var replay = Replay(data, flow, hash);
            if (replay != null) return replay;

            // A server-side provider lookup is required in every environment, including development.
            var verification = await google.GetAsync(context);
            if (!await VerifyRequestAsync(RequestFingerprint.RequiresIntegrity(context.EnvironmentId), request.IntegrityToken,
                () => verification.VerifyIntegrityAsync(RequestFingerprint.Redeem(profile, request), request.IntegrityToken)))
                return Reject("integrity_rejected");

            var purchase = await verification.ReadPurchaseAsync(request.PurchaseToken);
            var terms = FindAuthorization(data.LoadMap(authorizationKey), flow, request.ProfileId);
            var state = verification.Evaluate(purchase, RequestFingerprint.AccountId(profile), request.ProfileId, terms?.USku);
            if (state == GoogleOrderState.Invalid) return Reject("purchase_unverified");
            if (state == GoogleOrderState.Review)
                return await Review(terms == null ? "authorization_missing" : "purchase_product_or_state_mismatch");

            bool pending = state == GoogleOrderState.Deferred;
            DateTimeOffset? created = null;
            if (!pending && terms.PendingTokenHash == null)
                created = await verification.VerifyOrderCreationTimeAsync(purchase, request.PurchaseToken);

            var result = Settle(data, flow, terms, hash, pending, created, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (result.Status == PurchaseStatus.Rejected)
                return pending ? result : await Review(result.Reason);
            if (data.Changes.Count == 0) return result;
            try
            {
                return await data.CommitAsync(api, context, player)
                    ? result
                    : new PurchaseResult { Status = PurchaseStatus.Retry, Reason = "revision_changed" };
            }
            catch (InvalidOperationException error) when (!pending && error.InnerException is ApiException)
            {
                return await Review("protected_storage_rejected");
            }

            async Task<PurchaseResult> Review(string reason)
            {
                string reviewId = await PurchaseReviewQueue.EnqueueAsync(api, context, player, purchase, hash, reason,
                    terms?.CatalogListingId, terms?.RulesVersion);
                return new PurchaseResult { Status = PurchaseStatus.ReviewRequired, Reason = reason, ReviewId = reviewId };
            }
        }
    }
}
