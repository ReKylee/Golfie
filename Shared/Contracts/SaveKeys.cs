using System;
using System.Globalization;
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
        public const string ConfigKey = "golfie_economy";
        public const string IntegrityConfigKey = "golfie_require_integrity";
        public static string ConfigVersion(int version) => ConfigKey + "_v" + version.ToString(CultureInfo.InvariantCulture);
        public static readonly SaveKey<string> AccountId = new SaveKey<string>("account_id");
        public static readonly SaveKey<long> Revision = new SaveKey<long>("revision");
        public static readonly SaveKey<AttemptData> Attempt = new SaveKey<AttemptData>("attempt");
        public static readonly SaveKey<OfflinePermit> Offline = new SaveKey<OfflinePermit>("offline");
        public static readonly SaveKey<ProcessedBatch[]> Batches = new SaveKey<ProcessedBatch[]>("batches", Array.Empty<ProcessedBatch>());
        public static readonly SaveKey<int> Coins = new SaveKey<int>("coins");
        public static readonly SaveKey<int> Diamonds = new SaveKey<int>("diamonds");
        public static readonly SaveKey<int> Experience = new SaveKey<int>("xp");
        public static readonly SaveKey<int> ClubTier = new SaveKey<int>("club_tier");
        public static readonly SaveKey<int> Stickers = new SaveKey<int>("stickers");
        public static readonly SaveKey<int> GiftDay = new SaveKey<int>("gift_day");
        public static readonly SaveKey<int> DailyRewardLastDay = new SaveKey<int>("gift_last_day", -1);
        public static readonly DateTimeOffset FirstWinEpoch = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public static SaveKey<int> BestStars(int id) => new SaveKey<int>("course_" + Number(id) + "_stars");
        public static SaveKey<int> FirstWinTime(int id) => new SaveKey<int>("course_" + Number(id) + "_first_win");
        public static SaveKey<int> ItemCount(string uSku) => new SaveKey<int>("item_" + uSku.Replace('.', '_'));
        public static (SaveKey<int> Used, SaveKey<int> Week) FreeUses(string abilityId) =>
            (new SaveKey<int>("free_" + abilityId), new SaveKey<int>("week_" + abilityId, -1));
        public static SaveKey<Dictionary<string, PurchaseAuthorization>> PurchaseAuthorizations(string profileId) =>
            new SaveKey<Dictionary<string, PurchaseAuthorization>>("purchase_auth_" + profileId.Substring(0, 2).ToLowerInvariant());
        public static SaveKey<Dictionary<string, PurchaseReceipt>> PurchaseBucket(string hash) =>
            new SaveKey<Dictionary<string, PurchaseReceipt>>("orders_" + hash.Substring(0, 2));
        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}