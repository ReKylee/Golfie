using System;
using System.Collections.Generic;
using System.Security.Cryptography;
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
            if (previous.PendingTokenHash != null || !Contains(previous, now))
                return new PurchaseCheckout { Status = CheckoutStatus.Unavailable };
            return Checkout(previous, request.RequestId, accountId);
        }

        internal static PurchaseCheckout Prepare(PlayerData data, EconomyRules rules, PreparePurchaseRequest request,
            long now, string accountId, long assignmentEndsAt, string assignmentId, string assignmentHash)
        {
            var key = SaveKeys.PurchaseAuthorizations(request.RequestId);
            var authorizations = data.LoadMap(key);
            var receipts = data.LoadMap(SaveKeys.PurchaseBucket(request.RequestId));
            // Reserve a receipt slot for every outstanding checkout, including deferred payments.
            if (receipts.ContainsKey(request.RequestId) ||
                authorizations.Count >= EconomyLimits.AuthorizationsPerBucket ||
                receipts.Count + authorizations.Count >= EconomyLimits.PurchaseReceiptsPerBucket)
                return new PurchaseCheckout { Status = CheckoutStatus.Unavailable };

            var offer = rules.Offer(request.CatalogListingId, request.USku, PurchaseKind.Iap);
            if (offer == null || EconomyResources.OfferVersion(rules.Definition, request.CatalogListingId) != request.ExpectedRulesVersion)
                return new PurchaseCheckout { Status = CheckoutStatus.StaleTerms };
            long expiresAt = rules.PurchaseExpiresAt(offer, data, now);
            if (assignmentEndsAt > 0) expiresAt = Math.Min(expiresAt, assignmentEndsAt);
            if (expiresAt <= now) return new PurchaseCheckout { Status = CheckoutStatus.StaleTerms };
            var grants = rules.Item(offer.USku).Grants;
            if (data.LoadRecord(SaveKeys.Attempt) != null || !EconomyRules.CanGrant(data, grants))
                return new PurchaseCheckout { Status = CheckoutStatus.Unavailable };

            // Google does not supply a reliable start time for pending payments. A token created
            // before authorization cannot contain the nonce issued with this specific checkout.
            Span<byte> nonce = stackalloc byte[16];
            RandomNumberGenerator.Fill(nonce);
            var authorization = new PurchaseAuthorization
            {
                Nonce = new Guid(nonce).ToString("N"),
                AssignmentId = assignmentId,
                ConfigAssignmentHash = assignmentHash,
                CatalogListingId = offer.CatalogListingId,
                USku = offer.USku,
                RulesVersion = request.ExpectedRulesVersion,
                Grants = grants,
                IssuedAt = now,
                ExpiresAt = expiresAt
            };
            authorizations.Add(request.RequestId, authorization);
            data.SetRecord(key, authorizations);
            // The write lock serializes checkout without invalidating an unchanged wallet.
            data.SetRecord(SaveKeys.Revision, data.LoadRecord(SaveKeys.Revision));
            return Checkout(authorization, request.RequestId, accountId);
        }

        private static PurchaseCheckout Checkout(PurchaseAuthorization terms, string flow, string accountId) => new()
        {
            Status = CheckoutStatus.Authorized, Id = flow + terms.Nonce, AccountId = accountId, CatalogListingId = terms.CatalogListingId,
            USku = terms.USku, ExpiresAt = terms.ExpiresAt
        };

        internal static PurchaseAuthorization FindAuthorization(Dictionary<string, PurchaseAuthorization> authorizations,
            string flow, string profile) =>
            authorizations.TryGetValue(flow, out var terms) && profile.EndsWith(terms.Nonce, StringComparison.Ordinal)
                ? terms : null;

        internal static PurchaseResult Replay(PlayerData data, string flow, string tokenHash)
        {
            if (!data.LoadMap(SaveKeys.PurchaseBucket(flow)).TryGetValue(flow, out var receipt)) return null;
            if (receipt.TokenHash != tokenHash) return null;
            if (receipt.Refunded) return Reject("order_refunded");
            return new PurchaseResult { Status = PurchaseStatus.AlreadyGranted, Revision = data.LoadRecord(SaveKeys.Revision) };
        }

        internal static PurchaseResult Settle(PlayerData data, string flow, PurchaseAuthorization terms,
            string tokenHash, bool pending, DateTimeOffset? created, long now)
        {
            if (terms.PendingTokenHash != null && terms.PendingTokenHash != tokenHash)
                return Reject("authorization_bound_to_other_payment");
            var key = SaveKeys.PurchaseAuthorizations(flow);
            var authorizations = data.LoadMap(key);
            long revision = data.LoadRecord(SaveKeys.Revision);
            if (pending)
            {
                if (terms.PendingTokenHash == null)
                {
                    if (!Contains(terms, now)) return Reject("authorization_expired");
                    terms.PendingTokenHash = tokenHash;
                    data.SetRecord(key, authorizations);
                    data.SetRecord(SaveKeys.Revision, revision);
                }
                return new PurchaseResult { Status = PurchaseStatus.PendingPayment, Revision = revision };
            }

            if (terms.PendingTokenHash == null && (created == null || !Contains(terms, created.Value.ToUnixTimeSeconds())))
                return Reject("order_outside_authorized_window");

            var receiptKey = SaveKeys.PurchaseBucket(flow);
            var receipts = data.LoadMap(receiptKey);
            if (!EconomyRules.Grant(data, terms.Grants)) return Reject("grant_capacity");

            // Only a newly acquired, unique inventory item is attributable after a refund.
            // A wallet balance could contain both purchased and earned currency.
            List<string> revocable = null;
            int coins = 0, diamonds = 0;
            foreach (var grant in terms.Grants)
            {
                if (grant.Key == SaveKeys.Coins.Name) coins = grant.Amount;
                else if (grant.Key == SaveKeys.Diamonds.Name) diamonds = grant.Amount;
                else if (grant.Limit == 1 && SaveKeys.ItemSku(grant.Key) != null)
                    (revocable ??= new List<string>()).Add(grant.Key);
            }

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
            data.SetRecord(receiptKey, receipts);
            data.SetRecord(key, authorizations);
            data.SetRecord(SaveKeys.Revision, checked(++revision));
            return new PurchaseResult
            {
                Status = PurchaseStatus.Granted, CatalogListingId = terms.CatalogListingId, USku = terms.USku,
                CoinsDelta = coins, DiamondsDelta = diamonds,
                AssignmentId = terms.AssignmentId, ConfigAssignmentHash = terms.ConfigAssignmentHash,
                Revision = revision, Changes = data.IntegerChanges()
            };
        }

        private static bool Contains(PurchaseAuthorization authorization, long time) =>
            time >= authorization.IssuedAt && time < authorization.ExpiresAt;

        internal static PurchaseResult Reject(string reason) => new() { Status = PurchaseStatus.Rejected, Reason = reason };
    }
}
