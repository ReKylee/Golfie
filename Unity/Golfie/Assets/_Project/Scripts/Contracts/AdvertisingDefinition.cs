using System;
using Golfie.Save;

namespace Golfie.Contracts
{
    public enum AdPlacement
    {
        Continue, Win, Gift, Shop, Undo, Interstitial, MapBanner, ShopBanner
    }

    /// <summary>
    /// The accepted quote and the protected revision that paid it. A zero revision closes an unpaid ticket.
    /// </summary>
    [Serializable]
    public struct AdReceipt
    {
        public long Revision { get; set; }
        public RewardDefinition Reward { get; set; }
        public string AssignmentId { get; set; }
        public string ConfigAssignmentHash { get; set; }
    }

    [Serializable]
    public sealed class AdvertisingDefinition
    {
        public string NoAdsUSku = string.Empty;
        public string RewardedUndoAbilityId = string.Empty;
        public int DoubleWinDailyLimit;
        public int DoubleGiftDailyLimit;
        public int ShopDailyLimit;
        public int ShopDiamonds;
        public int UndoDailyLimit;
        public int InterstitialDailyLimit;
        public int MinimumWins;
        public int MinimumDays;
        public int LevelInterval;
        public int CooldownSeconds;
        public int PurchaseSuppressionDays;
        public bool RewardedContinue;
        public bool MapBanner;
        public bool ShopBanner;

        public bool RemovesAds(Func<SaveKey<int>, int> read) =>
            !string.IsNullOrEmpty(NoAdsUSku) && read(SaveKeys.ItemCount(NoAdsUSku)) > 0;

        /// <summary>
        /// The UI previews the same confirmed allowance the server checks before issuing a ticket.
        /// </summary>
        public bool Allows(AdPlacement placement, AttemptData attempt, long now, Func<SaveKey<int>, int> read)
        {
            if ((placement is AdPlacement.Undo or AdPlacement.Continue) != (attempt != null)) return false;
            int today = checked((int)(now / 86400));
            return placement switch
            {
                AdPlacement.MapBanner => MapBanner && !RemovesAds(read),
                AdPlacement.ShopBanner => ShopBanner && !RemovesAds(read),
                AdPlacement.Continue => RewardedContinue && attempt.Continues == 0,
                AdPlacement.Win => read(AdProgress.WinCoins) > 0 && CanUse(DoubleWinDailyLimit),
                AdPlacement.Gift => read(SaveKeys.DailyRewardLastDay) == today &&
                    (read(AdProgress.GiftCoins) > 0 || read(AdProgress.GiftDiamonds) > 0) && CanUse(DoubleGiftDailyLimit),
                AdPlacement.Shop => ShopDiamonds > 0 && CanUse(ShopDailyLimit),
                AdPlacement.Undo => !string.IsNullOrEmpty(RewardedUndoAbilityId) && CanUse(UndoDailyLimit),
                AdPlacement.Interstitial => InterstitialDailyLimit > 0 && !RemovesAds(read),
                _ => false
            };

            bool CanUse(int limit)
            {
                var allowance = AdProgress.Allowance(placement);
                return limit > 0 && (read(allowance.Day) != today || read(allowance.Uses) < limit);
            }
        }
    }

    /// <summary>
    /// Reward quotes and counters are part of the protected progress snapshot.
    /// </summary>
    public static class AdProgress
    {
        public static bool PaysCurrency(AdPlacement placement) =>
            placement is AdPlacement.Win or AdPlacement.Gift or AdPlacement.Shop;

        public static readonly SaveKey<int> WinCoins = new("ad_win_coins");
        public static readonly SaveKey<int> GiftCoins = new("ad_gift_coins");
        public static readonly SaveKey<int> GiftDiamonds = new("ad_gift_diamonds");
        private static readonly (SaveKey<int>, SaveKey<int>) Win = Counter("win");
        private static readonly (SaveKey<int>, SaveKey<int>) Gift = Counter("gift");
        private static readonly (SaveKey<int>, SaveKey<int>) Shop = Counter("shop");
        private static readonly (SaveKey<int>, SaveKey<int>) Undo = Counter("undo");

        private static (SaveKey<int>, SaveKey<int>) Counter(string name) =>
            (new SaveKey<int>("ad_day_" + name), new SaveKey<int>("ad_uses_" + name));

        public static (SaveKey<int> Day, SaveKey<int> Uses) Allowance(AdPlacement placement) => placement switch
        {
            AdPlacement.Win => Win,
            AdPlacement.Gift => Gift,
            AdPlacement.Shop => Shop,
            AdPlacement.Undo => Undo,
            _ => throw new ArgumentOutOfRangeException(nameof(placement))
        };
    }
}
