using System;
using System.Collections.Generic;

namespace Golfie.Contracts
{
    [Serializable]
    public sealed class PreparePurchaseRequest
    {
        public string RequestId { get; set; }
        public int ExpectedRulesVersion { get; set; }
        public string CatalogListingId { get; set; }
        public string USku { get; set; }
        public string IntegrityToken { get; set; }
    }

    [Serializable]
    public sealed class PurchaseCheckout
    {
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
        Granted = 0, AlreadyGranted = 1, Retry = 2, Rejected = 3,
        PendingPayment = 4, ReviewRequired = 5
    }

    [Serializable]
    public sealed class PurchaseResult
    {
        public PurchaseStatus Status { get; set; }
        public string Reason { get; set; }
        public string ReviewId { get; set; }
        public long Revision { get; set; }
        public Dictionary<string, int> Changes { get; set; } = new Dictionary<string, int>();
    }
}
