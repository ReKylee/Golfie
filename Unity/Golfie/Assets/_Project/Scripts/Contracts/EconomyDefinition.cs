using System;
using System.Text.RegularExpressions;

namespace Golfie.Contracts
{
    [Serializable]
    public sealed partial class EconomyDefinition
    {
        // Canonical ordered resource keys. This identity survives rollbacks and expiring UGS hashes.
        public string Version;
        public AdvertisingDefinition Advertising = new AdvertisingDefinition();
        public CourseCatalogDefinition[] CourseCatalogs = Array.Empty<CourseCatalogDefinition>();
        public WinDefinition Wins = new WinDefinition();
        public ProgressionDefinition Progression = new ProgressionDefinition();
        public RewardDefinition[] DailyGifts = Array.Empty<RewardDefinition>();
        public AbilityDefinition[] Abilities = Array.Empty<AbilityDefinition>();
        public ContinueDefinition Continue = new ContinueDefinition();
        public ClubDefinition Club = new ClubDefinition();
        public ShopCatalogDefinition[] ShopCatalogs = Array.Empty<ShopCatalogDefinition>();

        public static bool ValidId(string value) => value != null && value.Length <= 128 &&
            Regex.IsMatch(value, @"\A[a-z0-9]+(?:_[a-z0-9]+)*\z");
        public static bool ValidSku(string value) => value != null && value.Length <= 128 &&
            Regex.IsMatch(value, @"\Acom\.theclub\.golfie\.[a-z0-9]+(?:\.[a-z0-9]+)*\z");
    }

    [Serializable]
    public sealed class CourseCatalogDefinition
    {
        public string Id;
        public string MapPrefabAddress = string.Empty;
        public CourseDefinition[] Courses = Array.Empty<CourseDefinition>();
    }

    [Serializable]
    public sealed class CourseDefinition
    {
        public string Id;
        [NonSerialized] internal string AreaId;
        public string PreviousId = string.Empty;
        public bool Approved;
        public int MoveLimit;
        public int TwoStarMoves;
        public int ThreeStarMoves;
        public int CoinPickups;
        public int StickerBits;
    }

    [Serializable]
    public sealed class WinDefinition
    {
        public int XpCompletion;
        public int XpAdditionalStar;
        public int XpFirstCompletion;
        public int XpNewSticker;
        public int[] CoinsByStars = Array.Empty<int>();
        public int CoinsPerPickup;
        public int StickerSlots;
        public int StickersPerPage;
        public int DiamondsPerPage;

        /// <summary>
        /// Counts the unique album slots represented by a signed 32-bit ownership mask.
        /// </summary>
        public static int StickerCount(int mask)
        {
            int count = 0;
            for (uint bits = (uint)mask; bits != 0; bits &= bits - 1) count++;
            return count;
        }

        public int CoinsFor(int stars, int pickups)
        {
            if (stars < 1 || stars > 3) throw new ArgumentOutOfRangeException(nameof(stars));
            if (pickups < 0) throw new ArgumentOutOfRangeException(nameof(pickups));
            return checked(CoinsByStars[stars - 1] + CoinsPerPickup * pickups);
        }

        public int XpFor(int stars, bool firstWin, int newStickers)
        {
            if (stars < 1 || stars > 3) throw new ArgumentOutOfRangeException(nameof(stars));
            if (newStickers < 0) throw new ArgumentOutOfRangeException(nameof(newStickers));
            return checked(XpCompletion + XpAdditionalStar * (stars - 1) +
                (firstWin ? XpFirstCompletion : 0) + XpNewSticker * newStickers);
        }
    }

    [Serializable]
    public struct RankDefinition
    {
        public string Id;
        public string Title;
        public RgbaColor BadgeColor;
        public int MinimumLevel;
    }

    [Serializable]
    public struct RgbaColor
    {
        public float R;
        public float G;
        public float B;
        public float A;
    }

    [Serializable]
    public sealed class ClubDefinition
    {
        public int PortalTier;
        public int WindFieldTier;
        public int GoldTier;
        public ClubTierDefinition[] Tiers = Array.Empty<ClubTierDefinition>();
    }

    [Serializable]
    public struct ClubTierDefinition
    {
        public int CoinsPrice;
        public float LengthMultiplier;
        public int Bounces;
    }

    [Serializable]
    public struct RewardDefinition
    {
        public int Coins;
        public int Diamonds;
    }

    [Serializable]
    public sealed class AbilityDefinition
    {
        public string Id;
        public AbilityEffect Effect;
        public int CoinsPrice;
        public int InitialFreeUses;
        public int WeeklyFreeUses;
        public int MaxUsesPerAttempt;

        public static int WeekAt(long unixTime) => checked((int)((unixTime + 3 * 86400) / 604800));

        public int FreeUsesAvailable(int remaining, int lastWeek, int currentWeek)
        {
            if (lastWeek < 0) remaining = InitialFreeUses;
            return lastWeek < currentWeek ? Math.Max(remaining, WeeklyFreeUses) : remaining;
        }
    }

    public enum AbilityEffect { Undo = 0, Magnet = 1 }

    [Serializable]
    public sealed class ContinueDefinition
    {
        public int ExtraMoves;
        public int[] DiamondPrices = Array.Empty<int>();
    }

    public enum PurchaseKind { Wallet = 0, Iap = 1 }
    public enum SaleKind { Always = 0, Scheduled = 1, FirstWin = 2, Closed = 3 }

    [Serializable]
    public sealed class SaleDefinition
    {
        public SaleKind Kind;
        public long StartsAt;
        public long DurationSeconds;
        public string FirstWinCourseId = string.Empty;

        /// <summary>
        /// Returns the active window's expiry, or zero before it opens or after it closes.
        /// </summary>
        public long ExpiresAt(long now, long firstWinUnixTime = 0)
        {
            if (Kind == SaleKind.Always) return long.MaxValue;
            if (Kind == SaleKind.Closed) return 0;
            long from = Kind == SaleKind.Scheduled ? StartsAt : firstWinUnixTime;
            if (from <= 0 || now < from || now - from >= DurationSeconds) return 0;
            return checked(from + DurationSeconds);
        }
    }

    [Serializable]
    public sealed class ShopCatalogDefinition
    {
        public string Id;
        public ItemDefinition[] Items = Array.Empty<ItemDefinition>();
        public SaleDefinition Window = new SaleDefinition();
        public OfferDefinition[] Offers = Array.Empty<OfferDefinition>();
    }

    [Serializable]
    public sealed class OfferDefinition
    {
        public string CatalogListingId;
        public string USku;
        public PurchaseKind Kind;
        public int CoinsPrice;
        public int DiamondsPrice;
        public SaleDefinition Window = new SaleDefinition();
    }

    [Serializable]
    public sealed class ItemDefinition
    {
        public string USku;
        [NonSerialized] internal string ShopId;
        public GrantDefinition[] Grants = Array.Empty<GrantDefinition>();
    }

    [Serializable]
    public struct GrantDefinition
    {
        public string Key;
        public int Amount;
        public int Limit;
    }
}
