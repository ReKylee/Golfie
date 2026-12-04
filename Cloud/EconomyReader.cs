using System.IO;
using System.Runtime.Serialization.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Golfie.Courses;

namespace Golfie.Economy;

// Load once per approved rules version. Never populate missing fields from client defaults.
public static class EconomyReader
{
    public static (Economy Economy, CourseCatalog Courses) FromJson(string economyJson, string coursesJson)
    {
        var options = new JsonDocumentOptions { AllowDuplicateProperties = false };
        var root = JsonNode.Parse(economyJson, documentOptions: options);
        var shop = Required(root, "shop").AsObject();
        ConvertDictionary(shop, "skins");
        ConvertDictionary(shop, "offers");

        var economy = Deserialize<Economy>(root);
        var courses = Deserialize<CourseCatalog>(JsonNode.Parse(coursesJson, documentOptions: options));
        Validate(economy, courses);
        return (economy, courses);
    }

    private static T Deserialize<T>(JsonNode root)
    {
        // The [Serializable] contract requires all serialized fields, including private ones.
        var serializer = new DataContractJsonSerializer(typeof(T),
            new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
        using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(root));
        return (T)(serializer.ReadObject(stream) ?? throw new InvalidDataException($"Missing {typeof(T).Name}."));
    }

    // Published JSON can bypass Inspector constraints. Check it once before accepting the catalog.
    private static void Validate(Economy economy, CourseCatalog courses)
    {
        var curve = economy.Progression;
        if (economy.Version < 1 || curve.InitialRequirement < 1 || curve.Growth < 1 ||
            curve.MaximumRequirement < curve.InitialRequirement || curve.Titles.IsEmpty)
            throw new InvalidDataException("Invalid version, XP requirements or rank titles.");

        foreach (var rank in curve.Titles)
            if (!rank.HasTitle)
                throw new InvalidDataException("Missing rank title.");

        var rewards = economy.WinRewards;
        if (rewards.Album is not { StickerSlots: > 0 and <= StickerSet.Capacity, StickersPerPage: > 0, DiamondsPerPage: > 0 } ||
            rewards.Xp is not { Completion: > 0, AdditionalStar: >= 0, FirstCompletion: >= 0, NewSticker: >= 0 } ||
            rewards.Coins is not { OneStar: > 0, PerPickup: > 0 } ||
            rewards.Coins.TwoStars < rewards.Coins.OneStar || rewards.Coins.ThreeStars < rewards.Coins.TwoStars)
            throw new InvalidDataException("Invalid album or level payouts.");

        if (economy.DailyGifts.IsEmpty)
            throw new InvalidDataException("Configure at least one daily gift.");
        foreach (var gift in economy.DailyGifts)
            if (gift.Coins < 0 || gift.Diamonds < 0 || (gift.Coins == 0 && gift.Diamonds == 0))
                throw new InvalidDataException("Invalid daily gift payout.");

        static bool ValidBooster(BoosterOffer offer) =>
            offer.Coins > 0 && offer.WeeklyFreeUses >= 0 && offer.WeeklyFreeUses <= offer.InitialFreeUses;
        var prices = economy.Continues.DiamondPrices;
        if (!ValidBooster(economy.Undo) || !ValidBooster(economy.HoleMagnet) || economy.Continues.ExtraMoves < 1 || prices.IsEmpty)
            throw new InvalidDataException("Invalid in-level purchase.");
        for (int i = 0; i < prices.Length; i++)
            if (prices[i] <= (i == 0 ? 0 : prices[i - 1]))
                throw new InvalidDataException("Continue prices must be positive and increase with use.");

        if (economy.Ads is not { ShopDiamonds: > 0, ShopClaimsPerDay: >= 0, UndosPerDay: >= 0,
            WinDoublesPerDay: >= 0, GiftDoublesPerDay: >= 0, InterstitialsPerDay: >= 0, MinimumWins: >= 0,
            MinimumInstallDays: >= 0, LevelsBetweenAds: >= 0, SecondsBetweenAds: >= 0, AdFreeDaysAfterPurchase: >= 0 })
            throw new InvalidDataException("Invalid ad limits or payouts.");

        var club = economy.Club;
        bool ValidTier(int tier) => tier >= 0 && tier <= club.Count;
        if (!ValidTier(club.GoldTier) || !ValidTier(club.PortalTier) || !ValidTier(club.WindFieldTier))
            throw new InvalidDataException("Invalid Club unlock tier.");

        var shop = economy.Shop;
        static bool ValidPromotion(TimedOffer offer) =>
            offer.Hours > 0 && offer.Bonus.Coins >= 0 && offer.Bonus.Diamonds >= 0;
        if (shop.diamondPacks == null || !System.Array.TrueForAll(shop.diamondPacks, amount => amount > 0) ||
            !ValidPromotion(shop.StarterPack) || !ValidPromotion(shop.SkinBundle) ||
            shop.WeekendSkinDiscountPercent is < 0 or > 100 || shop.WeekendBundleBonusPercent < 0)
            throw new InvalidDataException("Invalid shop promotions or Diamond packs.");

        if (economy.RelationshipError(courses) is string error)
            throw new InvalidDataException(error);
    }

    private static JsonNode Required(JsonNode parent, string field) =>
        parent?[field] ?? throw new InvalidDataException($"Missing economy field '{field}'.");

    // JsonUtility exports dictionaries as lowercase key/value arrays.
    private static void ConvertDictionary(JsonObject shop, string field)
    {
        var entries = new JsonObject();
        foreach (var row in Required(shop, field).AsArray())
        {
            string id = Required(row, "key").GetValue<string>();
            if (entries.ContainsKey(id))
                throw new InvalidDataException($"Duplicate {field} ID '{id}'.");
            entries.Add(id, Required(row, "value").DeepClone());
        }
        shop[field] = entries;
    }
}
