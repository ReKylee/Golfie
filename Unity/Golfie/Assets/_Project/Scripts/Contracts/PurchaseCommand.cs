using System;
using System.Collections.Generic;

namespace Golfie.Contracts
{
    [Serializable]
    public sealed class PreparePurchaseRequest
    {
        public string RequestId { get; set; }
        public string ExpectedRulesVersion { get; set; }
        public string CatalogListingId { get; set; }
        public string USku { get; set; }
        public string IntegrityToken { get; set; }
    }

    public enum CheckoutStatus { Unavailable, StaleTerms, Authorized }

    [Serializable]
    public sealed class PurchaseCheckout
    {
        public CheckoutStatus Status { get; set; }
        public string Id { get; set; }
        public string AccountId { get; set; }
        public string CatalogListingId { get; set; }
        public string USku { get; set; }
        public long ExpiresAt { get; set; }
    }

    [Serializable]
    public sealed class RedeemPurchaseRequest
    {
        public string ProfileId { get; set; }
        public string PurchaseToken { get; set; }
        public string IntegrityToken { get; set; }
    }

    public enum PurchaseStatus
    {
        Rejected = 0, Granted = 1, AlreadyGranted = 2, Retry = 3,
        PendingPayment = 4, ReviewRequired = 5
    }

    [Serializable]
    public sealed class PurchaseResult
    {
        public PurchaseStatus Status { get; set; }
        public string USku { get; set; }
        public string Reason { get; set; }
        public string ReviewId { get; set; }
        public long Revision { get; set; }
        public Dictionary<string, int> Changes { get; set; } = new Dictionary<string, int>();
    }

    [Serializable]
    public sealed class PurchaseAuthorization
    {
        public string CatalogListingId { get; set; }
        public string RulesVersion { get; set; }
        public string USku { get; set; }
        public GrantDefinition[] Grants { get; set; }
        public long IssuedAt { get; set; }
        public long ExpiresAt { get; set; }
        public string PendingTokenHash { get; set; }
    }

    [Serializable]
    public sealed class PurchaseReceipt
    {
        public string TokenHash { get; set; }
        public string CatalogListingId { get; set; }
        public string RulesVersion { get; set; }
        public string[] RevocableGrants { get; set; } = Array.Empty<string>();
        public bool NeedsRefundReview { get; set; }
        public bool Refunded { get; set; }
    }
}
