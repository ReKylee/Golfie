using System;

namespace Golfie.Contracts
{
    public static class EconomyLimits
    {
        public const int BatchCommands = OfflineClaims;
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
}
