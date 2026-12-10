using System;
using Golfie.Contracts;
using Golfie.Save;

namespace Golfie.Cloud
{
    /// <summary>Single-use purchase authority and the protected transaction that consumes it.</summary>
    internal static class PurchaseRules
    {
        internal static PurchaseCheckout Prepare(PlayerData data, EconomyRules rules,
            PreparePurchaseRequest request, long now, string accountId)
        {
            if (rules.Definition.Version != request.ExpectedRulesVersion)
                throw new InvalidOperationException("The displayed purchase terms changed; refresh before purchasing.");
            var offer = rules.Offer(request.CatalogListingId, request.USku, PurchaseKind.Iap)
                ?? throw new InvalidOperationException("The purchase listing is unavailable.");
            var key = SaveKeys.PurchaseAuthorizations(request.RequestId);
            var authorizations = data.Authorizations(key);
            if (authorizations.TryGetValue(request.RequestId, out var previous))
            {
                if (previous.CatalogListingId != request.CatalogListingId ||
                    previous.RulesVersion != request.ExpectedRulesVersion)
                    throw new InvalidOperationException("The purchase flow ID is already bound to another request.");
                if (!Contains(previous, now))
                    throw new InvalidOperationException("This purchase authorization expired. Start a new purchase flow.");
                return Checkout(previous);
            }

            if (authorizations.Count >= EconomyLimits.AuthorizationsPerBucket)
                throw new InvalidOperationException(
                    "Unresolved purchase authorization storage is full for this flow bucket. " +
                    "Support must resolve provider records before another payment; expired records are not proof of cancellation.");
            long expiresAt = rules.PurchaseExpiresAt(offer, data, now);
            if (data.Load(SaveKeys.Attempt) != null || expiresAt <= now ||
                !EconomyRules.CanGrant(data, rules.Item(offer.USku).Grants, false))
                throw new InvalidOperationException("The purchase is not currently available.");

            var authorization = new PurchaseAuthorization
            {
                CatalogListingId = offer.CatalogListingId, RulesVersion = rules.Definition.Version,
                IssuedAt = now, ExpiresAt = expiresAt
            };
            authorizations.Add(request.RequestId, authorization);
            data.Set(key, authorizations);
            // Metadata writes use the same CAS lock without making an unchanged wallet revision stale.
            data.Set(SaveKeys.Revision, data.Load(SaveKeys.Revision));
            return Checkout(authorization);

            PurchaseCheckout Checkout(PurchaseAuthorization value) => new()
            {
                Id = request.RequestId, AccountId = accountId, CatalogListingId = value.CatalogListingId,
                USku = offer.USku, ExpiresAt = value.ExpiresAt
            };
        }

        internal static PurchaseResult Replay(PlayerData data, string profileId, string tokenHash)
        {
            if (!data.Orders(SaveKeys.PurchaseBucket(tokenHash)).TryGetValue(tokenHash, out var receipt)) return null;
            return receipt.ProfileId == profileId
                ? new PurchaseResult { Status = PurchaseStatus.AlreadyGranted, Revision = data.Load(SaveKeys.Revision) }
                : Reject("purchase_profile_mismatch");
        }

        internal static PurchaseResult BindPending(PlayerData data, string profileId, string tokenHash, long now)
        {
            var key = SaveKeys.PurchaseAuthorizations(profileId);
            var authorizations = data.Authorizations(key);
            if (!authorizations.TryGetValue(profileId, out var authorization)) return Reject("authorization_missing");
            if (authorization.PendingTokenHash != null && authorization.PendingTokenHash != tokenHash)
                return Reject("authorization_bound_to_other_payment");
            if (authorization.PendingTokenHash == null)
            {
                if (!Contains(authorization, now)) return Reject("authorization_expired");
                authorization.PendingTokenHash = tokenHash;
                data.Set(key, authorizations);
                data.Set(SaveKeys.Revision, data.Load(SaveKeys.Revision));
            }
            return new PurchaseResult
            {
                Status = PurchaseStatus.PendingPayment, Reason = "payment_pending", Revision = data.Load(SaveKeys.Revision)
            };
        }

        internal static PurchaseResult Complete(PlayerData data, EconomyRules rules, string profileId,
            string tokenHash, DateTimeOffset? verifiedOrderCreatedAt)
        {
            var replay = Replay(data, profileId, tokenHash);
            if (replay != null) return replay;
            var authorizationKey = SaveKeys.PurchaseAuthorizations(profileId);
            var authorizations = data.Authorizations(authorizationKey);
            if (!authorizations.TryGetValue(profileId, out var authorization)) return Reject("authorization_missing");
            if (authorization.PendingTokenHash != null && authorization.PendingTokenHash != tokenHash)
                return Reject("authorization_bound_to_other_payment");
            if (authorization.PendingTokenHash != tokenHash &&
                (verifiedOrderCreatedAt == null || !Contains(authorization, verifiedOrderCreatedAt.Value.ToUnixTimeSeconds())))
                return Reject("order_outside_authorized_window");
            if (rules.Definition.Version != authorization.RulesVersion ||
                rules.Offer(authorization.CatalogListingId, PurchaseKind.Iap) is not { } offer)
                return Reject("authorized_terms_missing");

            var receiptKey = SaveKeys.PurchaseBucket(tokenHash);
            var receipts = data.Orders(receiptKey);
            if (receipts.Count >= EconomyLimits.PurchaseReceiptsPerBucket)
                return Reject("order_archive_capacity_support_required");
            long revision = checked(data.Load(SaveKeys.Revision) + 1);
            if (!EconomyRules.Grant(data, rules.Item(offer.USku).Grants, true)) return Reject("grant_capacity");

            receipts.Add(tokenHash, new PurchaseReceipt
            {
                ProfileId = profileId, CatalogListingId = authorization.CatalogListingId,
                RulesVersion = authorization.RulesVersion
            });
            authorizations.Remove(profileId);
            data.Set(receiptKey, receipts);
            data.Set(authorizationKey, authorizations);
            data.Set(SaveKeys.Revision, revision);
            return new PurchaseResult { Status = PurchaseStatus.Granted, Revision = revision, Changes = data.IntegerChanges() };
        }

        private static bool Contains(PurchaseAuthorization authorization, long time) =>
            time >= authorization.IssuedAt && time < authorization.ExpiresAt;

        private static PurchaseResult Reject(string reason) => new() { Status = PurchaseStatus.Rejected, Reason = reason };
    }
}
