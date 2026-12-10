using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Google.Apis.AndroidPublisher.v3.Data;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;

namespace Golfie.Cloud
{
    public sealed partial class PlayerEconomy
    {
        [CloudCodeFunction("PreparePurchase", Access.Player)]
        public async Task<PurchaseCheckout> PreparePurchase([CloudCodeService] IExecutionContext context,
            PreparePurchaseRequest request)
        {
            string player = Player(context), profile = Profile(context);
            if (request == null || request.ExpectedRulesVersion <= 0 || !Guid.TryParseExact(request.RequestId, "N", out _) ||
                !EconomyIndex.ValidId(request.CatalogListingId) || !EconomyIndex.ValidSku(request.USku))
                throw new ArgumentException("Invalid purchase request.");
            var active = await _rules.ActiveAsync(context);
            if (!await VerifyRequestAsync(active.RequiresIntegrity, request.IntegrityToken,
                async () => await (await _google.GetAsync(context)).VerifyIntegrityAsync(
                    RequestFingerprint.Checkout(profile, request), request.IntegrityToken)))
                throw new UnauthorizedAccessException("Google Play integrity verification failed.");

            var authorizationKey = SaveKeys.PurchaseAuthorizations(request.RequestId);
            var data = await PlayerData.ReadAsync(_api, context, player, new[] { authorizationKey.Name });
            if (data.RevisionLock == null) throw new InvalidOperationException("Open a session before purchasing.");
            EconomyRules rules;
            if (data.Authorizations(authorizationKey).TryGetValue(request.RequestId, out var previous))
            {
                // An exact retry keeps its original window; it cannot renew an expired authorization.
                rules = await _rules.VersionAsync(context, previous.RulesVersion);
            }
            else
            {
                rules = active.Rules;
                if (rules.Definition.Version != request.ExpectedRulesVersion)
                    throw new InvalidOperationException("The displayed purchase terms changed; refresh before purchasing.");
                var offer = rules.Offer(request.CatalogListingId, request.USku, PurchaseKind.Iap)
                    ?? throw new InvalidOperationException("The purchase listing is unavailable.");
                data = await PlayerData.ReadAsync(_api, context, player,
                    rules.PurchaseKeys(offer).Append(authorizationKey.Name).Append(SaveKeys.Attempt.Name));
            }
            var checkout = PurchaseRules.Prepare(data, rules, request,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds(), RequestFingerprint.AccountId(profile));
            if (data.Changes.Count > 0 && !await data.CommitAsync(_api, context, player))
                throw new InvalidOperationException("The account changed; retry the same purchase request.");
            return checkout;
        }

        [CloudCodeFunction("RedeemPurchase", Access.Player)]
        public async Task<PurchaseResult> RedeemPurchase([CloudCodeService] IExecutionContext context,
            RedeemPurchaseRequest request)
        {
            string player = Player(context), profile = Profile(context);
            if (request == null || !Guid.TryParseExact(request.ProfileId, "N", out _) ||
                request.PurchaseToken is not { Length: > 0 and <= 16384 })
                return Reject("request_invalid");
            string hash = RequestFingerprint.PurchaseToken(request.PurchaseToken);
            var receiptKey = SaveKeys.PurchaseBucket(hash);
            var authorizationKey = SaveKeys.PurchaseAuthorizations(request.ProfileId);
            var data = await PlayerData.ReadAsync(_api, context, player, new[] { receiptKey.Name, authorizationKey.Name });
            var replay = PurchaseRules.Replay(data, request.ProfileId, hash);
            if (replay != null) return replay;
            if (data.RevisionLock == null) return Reject("open_session_required");
            bool requiresIntegrity = await _rules.RequiresIntegrityAsync(context);
            if (!await VerifyRequestAsync(requiresIntegrity, request.IntegrityToken,
                async () => await (await _google.GetAsync(context)).VerifyIntegrityAsync(
                    RequestFingerprint.Redeem(profile, request), request.IntegrityToken)))
                return Reject("integrity_rejected");
            // Even development must verify the actual Google payment and its bound owner/flow.
            var verification = await _google.GetAsync(context);

            string accountId = RequestFingerprint.AccountId(profile);
            var authorization = data.Authorizations(authorizationKey).GetValueOrDefault(request.ProfileId);
            if (authorization == null) return await ReviewUnknown("authorization_missing");
            EconomyRules rules;
            try { rules = await _rules.VersionAsync(context, authorization.RulesVersion); }
            catch (InvalidDataException) { return await ReviewUnknown("authorized_terms_missing"); }
            var offer = rules.Offer(authorization.CatalogListingId, PurchaseKind.Iap);
            if (offer == null) return await ReviewUnknown("authorized_listing_missing");

            data = await PlayerData.ReadAsync(_api, context, player,
                rules.Item(offer.USku).Grants.Select(grant => grant.Key).Append(receiptKey.Name).Append(authorizationKey.Name));
            replay = PurchaseRules.Replay(data, request.ProfileId, hash);
            if (replay != null) return replay;
            var current = data.Authorizations(authorizationKey).GetValueOrDefault(request.ProfileId);
            if (current == null) return await ReviewUnknown("authorization_missing");
            if (current.RulesVersion != authorization.RulesVersion || current.CatalogListingId != authorization.CatalogListingId)
                return new PurchaseResult { Status = PurchaseStatus.Retry, Reason = "authorization_changed" };
            authorization = current;

            var purchase = await verification.VerifyPurchaseAsync(accountId, request.ProfileId,
                offer.USku, request.PurchaseToken, includePending: true);
            if (purchase == null) return await ReviewUnknown("purchase_product_or_state_mismatch");
            if (purchase.PurchaseStateContext.PurchaseState == "PENDING")
            {
                var pending = PurchaseRules.BindPending(data, request.ProfileId, hash, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                if (pending.Status != PurchaseStatus.PendingPayment || data.Changes.Count == 0) return pending;
                return await data.CommitAsync(_api, context, player) ? pending :
                    new PurchaseResult { Status = PurchaseStatus.Retry, Reason = "revision_changed" };
            }
            if (purchase.AcknowledgementState != "ACKNOWLEDGEMENT_STATE_PENDING" ||
                purchase.ProductLineItem[0].ProductOfferDetails.ConsumptionState != "CONSUMPTION_STATE_YET_TO_BE_CONSUMED")
                return await Review(purchase, "paid_order_already_acknowledged_or_consumed");

            DateTimeOffset? createdAt = null;
            if (authorization.PendingTokenHash == null)
            {
                createdAt = await verification.VerifyOrderCreationTimeAsync(purchase, request.PurchaseToken);
                if (createdAt == null) return await Review(purchase, "order_creation_evidence_missing");
            }
            var result = PurchaseRules.Complete(data, rules, request.ProfileId, hash, createdAt);
            if (result.Status != PurchaseStatus.Granted) return await Review(purchase, result.Reason);
            try
            {
                if (!await data.CommitAsync(_api, context, player))
                    return new PurchaseResult { Status = PurchaseStatus.Retry, Reason = "revision_changed" };
            }
            catch (InvalidOperationException error) when (error.InnerException is ApiException)
            {
                return await Review(purchase, "protected_storage_rejected");
            }
            // Unity IAP acknowledges only after this durable commit. A lost response replays its receipt.
            return result;

            async Task<PurchaseResult> ReviewUnknown(string reason)
            {
                var verified = await verification.ReadPurchaseForReviewAsync(accountId, request.ProfileId, request.PurchaseToken);
                return verified == null ? Reject("purchase_unverified") : await Review(verified, reason);
            }

            async Task<PurchaseResult> Review(ProductPurchaseV2 verified, string reason)
            {
                string reviewId = await PurchaseReviewQueue.EnqueueAsync(_api, context, player, verified, hash, reason,
                    authorization?.CatalogListingId, authorization?.RulesVersion ?? 0);
                return new PurchaseResult { Status = PurchaseStatus.ReviewRequired, Reason = reason, ReviewId = reviewId };
            }
        }

        private static PurchaseResult Reject(string reason) => new() { Status = PurchaseStatus.Rejected, Reason = reason };
    }
}
