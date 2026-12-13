using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Cloud
{
    /// <summary>
    /// A verified Google profile identifies exactly one checkout on its protected player.
    /// Approval captures the terms so deferred payments never depend on a later catalog.
    /// </summary>
    internal static class PurchaseRules
    {
        internal static PurchaseCheckout Resume(PurchaseAuthorization previous, PreparePurchaseRequest request,
            long now, string accountId)
        {
            if (previous.CatalogListingId != request.CatalogListingId || previous.USku != request.USku ||
                previous.RulesVersion != request.ExpectedRulesVersion)
                throw new InvalidOperationException("The purchase flow belongs to different terms.");
            if (!Contains(previous, now))
                throw new InvalidOperationException("This checkout expired. Start a new purchase.");
            return Checkout(previous, request.RequestId, accountId);
        }

        internal static PurchaseCheckout Prepare(PlayerData data, EconomyRules rules, PreparePurchaseRequest request,
            long now, string accountId, long assignmentEndsAt)
        {
            var key = SaveKeys.PurchaseAuthorizations(request.RequestId);
            var authorizations = data.LoadMap(key);
            var receipts = data.LoadMap(SaveKeys.PurchaseBucket(request.RequestId));
            if (receipts.ContainsKey(request.RequestId))
                throw new InvalidOperationException("The purchase flow has already completed.");
            if (authorizations.Count >= EconomyLimits.AuthorizationsPerBucket ||
                receipts.Count >= EconomyLimits.PurchaseReceiptsPerBucket)
                throw new InvalidOperationException("Resolve outstanding payments before opening a new checkout.");

            var offer = rules.Offer(request.CatalogListingId, request.USku, PurchaseKind.Iap);
            if (offer == null || EconomyResources.OfferVersion(rules.Definition, request.CatalogListingId) != request.ExpectedRulesVersion)
                return new PurchaseCheckout { Status = CheckoutStatus.StaleTerms };
            long expiresAt = rules.PurchaseExpiresAt(offer, data, now);
            if (assignmentEndsAt > 0) expiresAt = Math.Min(expiresAt, assignmentEndsAt);
            if (expiresAt <= now) return new PurchaseCheckout { Status = CheckoutStatus.StaleTerms };
            var grants = rules.Item(offer.USku).Grants;
            if (data.Load(SaveKeys.Attempt) != null || !EconomyRules.CanGrant(data, grants))
                return new PurchaseCheckout { Status = CheckoutStatus.Unavailable };

            var authorization = new PurchaseAuthorization
            {
                CatalogListingId = offer.CatalogListingId,
                USku = offer.USku,
                RulesVersion = request.ExpectedRulesVersion,
                Grants = grants,
                IssuedAt = now,
                ExpiresAt = expiresAt
            };
            authorizations.Add(request.RequestId, authorization);
            data.Set(key, authorizations);
            // The write lock serializes checkout without invalidating an unchanged wallet.
            data.Set(SaveKeys.Revision, data.Load(SaveKeys.Revision));
            return Checkout(authorization, request.RequestId, accountId);
        }

        private static PurchaseCheckout Checkout(PurchaseAuthorization terms, string flow, string accountId) => new()
        {
            Status = CheckoutStatus.Authorized, Id = flow, AccountId = accountId, CatalogListingId = terms.CatalogListingId,
            USku = terms.USku, ExpiresAt = terms.ExpiresAt
        };

        internal static PurchaseResult Replay(PlayerData data, string flow, string tokenHash)
        {
            if (!data.LoadMap(SaveKeys.PurchaseBucket(flow)).TryGetValue(flow, out var receipt)) return null;
            if (receipt.TokenHash != tokenHash) return null;
            if (receipt.Refunded) return Reject("order_refunded");
            return new PurchaseResult { Status = PurchaseStatus.AlreadyGranted, Revision = data.Load(SaveKeys.Revision) };
        }

        internal static PurchaseResult Settle(PlayerData data, string flow, PurchaseAuthorization terms,
            string tokenHash, bool pending, DateTimeOffset? created, long now)
        {
            if (terms.PendingTokenHash != null && terms.PendingTokenHash != tokenHash)
                return Reject("authorization_bound_to_other_payment");
            var key = SaveKeys.PurchaseAuthorizations(flow);
            var authorizations = data.LoadMap(key);
            long revision = data.Load(SaveKeys.Revision);
            if (pending)
            {
                if (terms.PendingTokenHash == null)
                {
                    if (!Contains(terms, now)) return Reject("authorization_expired");
                    terms.PendingTokenHash = tokenHash;
                    data.Set(key, authorizations);
                    data.Set(SaveKeys.Revision, revision);
                }
                return new PurchaseResult { Status = PurchaseStatus.PendingPayment, Revision = revision };
            }

            if (terms.PendingTokenHash == null && (created == null || !Contains(terms, created.Value.ToUnixTimeSeconds())))
                return Reject("order_outside_authorized_window");

            var receiptKey = SaveKeys.PurchaseBucket(flow);
            var receipts = data.LoadMap(receiptKey);
            if (receipts.Count >= EconomyLimits.PurchaseReceiptsPerBucket)
                return Reject("order_archive_capacity_support_required");
            if (!EconomyRules.Grant(data, terms.Grants)) return Reject("grant_capacity");

            // Only a newly acquired, unique inventory item is attributable after a refund.
            // A wallet balance could contain both purchased and earned currency.
            List<string> revocable = null;
            foreach (var grant in terms.Grants)
                if (grant.Limit == 1 && SaveKeys.ItemSku(grant.Key) != null)
                    (revocable ??= new List<string>()).Add(grant.Key);

            receipts.Add(flow, new PurchaseReceipt
            {
                TokenHash = tokenHash,
                CatalogListingId = terms.CatalogListingId,
                RulesVersion = terms.RulesVersion,
                RevocableGrants = revocable?.ToArray() ?? Array.Empty<string>(),
                NeedsRefundReview = (revocable?.Count ?? 0) != terms.Grants.Length
            });
            AdvertisementLedger.RecordPurchase(data, now);
            authorizations.Remove(flow);
            data.Set(receiptKey, receipts);
            data.Set(key, authorizations);
            data.Set(SaveKeys.Revision, checked(++revision));
            return new PurchaseResult
            {
                Status = PurchaseStatus.Granted, USku = terms.USku,
                Revision = revision, Changes = data.IntegerChanges()
            };
        }

        private static bool Contains(PurchaseAuthorization authorization, long time) =>
            time >= authorization.IssuedAt && time < authorization.ExpiresAt;

        internal static PurchaseResult Reject(string reason) => new() { Status = PurchaseStatus.Rejected, Reason = reason };
    }
}
