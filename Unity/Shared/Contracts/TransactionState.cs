using System;

namespace Golfie.Contracts
{
    public static class EconomyLimits
    {
        public const string ModuleName = "GolfieEconomy";
        public const int BatchCommands = 4;
        public const int AtomicKeys = 20;
        public const int OfflineClaims = 6;
        public const int OfflineLifetimeSeconds = 7 * 24 * 60 * 60;
        public const int RecentBatches = 32;
        public const int PurchaseWindowSeconds = 15 * 60;
        public const int AuthorizationsPerBucket = 512;
        public const int PurchaseReceiptsPerBucket = 4096;
    }

    [Serializable]
    public sealed class ProcessedBatch
    {
        public string Id { get; set; }
        public string Hash { get; set; }
        public BatchResult Result { get; set; }
    }

    [Serializable]
    public sealed class PurchaseAuthorization
    {
        public string CatalogListingId { get; set; }
        public int RulesVersion { get; set; }
        public long IssuedAt { get; set; }
        public long ExpiresAt { get; set; }
        public string PendingTokenHash { get; set; }
    }

    [Serializable]
    public sealed class PurchaseReceipt
    {
        public string ProfileId { get; set; }
        public string CatalogListingId { get; set; }
        public int RulesVersion { get; set; }
    }
}
