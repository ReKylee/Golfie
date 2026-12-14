using System;
using System.Collections.Generic;
using Golfie.Contracts;

namespace Golfie.Save
{
    public readonly struct SaveKey<T>
    {
        public string Name { get; }
        public T DefaultValue { get; }

        public SaveKey(string name, T defaultValue = default)
        {
            Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException(nameof(name)) : name;
            DefaultValue = defaultValue;
        }
    }

    public static class SaveKeys
    {
        public const string ProgressChanged = "golfie_progress_changed";
        public const string AssignmentChanged = "golfie_assignment_changed";
        public static readonly SaveKey<Dictionary<string, int>> Progress = new("progress");
        public static readonly SaveKey<string> AccountId = new SaveKey<string>("account_id");
        public static readonly SaveKey<long> Revision = new SaveKey<long>("revision");
        public static readonly SaveKey<AttemptData> Attempt = new SaveKey<AttemptData>("attempt");
        public static readonly SaveKey<OfflinePermit> Offline = new SaveKey<OfflinePermit>("offline");
        public static readonly SaveKey<ProcessedBatch[]> Batches = new SaveKey<ProcessedBatch[]>("batches", Array.Empty<ProcessedBatch>());
        public static readonly SaveKey<int> Coins = new SaveKey<int>("coins");
        public static readonly SaveKey<int> Diamonds = new SaveKey<int>("diamonds");
        public static readonly SaveKey<int> Experience = new(LeaderboardIds.Xp);
        public static readonly SaveKey<int> TotalStars = new(LeaderboardIds.Stars);
        public static readonly SaveKey<int> ClubTier = new SaveKey<int>("club_tier");
        public static readonly SaveKey<int> Stickers = new(LeaderboardIds.Stickers);
        public static readonly SaveKey<int> GiftDay = new SaveKey<int>("gift_day");
        public static readonly SaveKey<int> DailyRewardLastDay = new SaveKey<int>("gift_last_day", -1);
        public static readonly DateTimeOffset FirstWinEpoch = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public static SaveKey<int> BestStars(string id) => new SaveKey<int>("course_" + id + "_stars");
        public static SaveKey<int> FirstWinTime(string id) => new SaveKey<int>("course_" + id + "_first_win");
        private const string ItemPrefix = "item_";
        public static SaveKey<int> ItemCount(string uSku) => new SaveKey<int>(ItemPrefix + uSku.Replace('.', '_'));

        public static string ItemSku(string key)
        {
            if (key == null || !key.StartsWith(ItemPrefix, StringComparison.Ordinal) || key.IndexOf('.') >= 0) return null;
            string sku = key.Substring(ItemPrefix.Length).Replace('_', '.');
            return EconomyDefinition.ValidSku(sku) ? sku : null;
        }

        public static (SaveKey<int> Remaining, SaveKey<int> Week) FreeUses(string abilityId) =>
            (new SaveKey<int>("free_" + abilityId), new SaveKey<int>("week_" + abilityId, -1));
        public static SaveKey<Dictionary<string, PurchaseAuthorization>> PurchaseAuthorizations(string profileId) =>
            new SaveKey<Dictionary<string, PurchaseAuthorization>>("purchase_auth_" + profileId.Substring(0, 2).ToLowerInvariant());
        public static SaveKey<Dictionary<string, PurchaseReceipt>> PurchaseBucket(string profileId) =>
            new SaveKey<Dictionary<string, PurchaseReceipt>>("orders_" + profileId.Substring(0, 2).ToLowerInvariant());
    }
}
