using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.Json;
using Golfie.Courses;

namespace Golfie.Economy;

// Load once per approved rules version. Never populate missing fields from client defaults.
public static class EconomyReader
{
    public static (Economy Economy, CourseCatalog Courses) FromJson(string economyJson, string coursesJson)
    {
        var options = new JsonDocumentOptions { AllowDuplicateProperties = false };
        using var document = JsonDocument.Parse(economyJson, options);
        using var courseDocument = JsonDocument.Parse(coursesJson, options);
        var shop = Field(document.RootElement, "shop", JsonValueKind.Object);
        CheckFields(shop, "items", "catalogs");
        var items = Field(shop, "items", JsonValueKind.Array);
        var catalogs = Field(shop, "catalogs", JsonValueKind.Array);
        foreach (var catalog in catalogs.EnumerateArray())
        {
            CheckFields(catalog, "offers", "window");
            foreach (var offer in Field(catalog, "offers", JsonValueKind.Array).EnumerateArray())
            {
                if (!Shop.IsListingId(Field(offer, "catalogListingId", JsonValueKind.String).GetString()))
                    throw new InvalidDataException("Invalid catalogListingId.");
                CheckContract(offer, isOffer: true);
            }
        }
        foreach (var item in items.EnumerateArray())
            CheckContract(item, isOffer: false);

        var economy = Deserialize<Economy>(economyJson);
        BindItems(economy.Shop, items, catalogs);
        var courses = Deserialize<CourseCatalog>(coursesJson);
        if (economy.RelationshipError(courses) is string error)
            throw new InvalidDataException(error);
        return (economy, courses);
    }

    private static T Deserialize<T>(string json)
    {
        // The [Serializable] contract requires all serialized fields, including private ones.
        var serializer = new DataContractJsonSerializer(typeof(T),
            new DataContractJsonSerializerSettings
            {
                KnownTypes = [typeof(Skin), typeof(Bundle), typeof(WalletOffer), typeof(IapOffer)]
            });
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json), writable: false);
        return (T)(serializer.ReadObject(stream) ?? throw new InvalidDataException($"Missing {typeof(T).Name}."));
    }

    private static void BindItems(Shop shop, JsonElement items, JsonElement catalogs)
    {
        var definitions = Deserialize<ShopItem[]>(items.GetRawText());
        var bySku = new Dictionary<string, ShopItem>(StringComparer.Ordinal);
        foreach (var item in definitions)
            if (!bySku.TryAdd(item.USku, item))
                throw new InvalidDataException($"Duplicate item '{item.USku}'.");

        var used = new HashSet<ShopItem>();
        T Resolve<T>(JsonElement sku) where T : ShopItem
        {
            if (sku.ValueKind != JsonValueKind.String || !bySku.TryGetValue(sku.GetString()!, out var item) || item is not T reward)
                throw new InvalidDataException($"Expected a {typeof(T).Name} reference, got '{sku}'.");
            used.Add(reward);
            return reward;
        }

        foreach (var (item, row) in definitions.Zip(items.EnumerateArray()))
            if (item is Bundle bundle)
                bundle.Bind(Field(row, "skins", JsonValueKind.Array).EnumerateArray().Select(Resolve<Skin>).ToArray());
        foreach (var (catalog, data) in shop.Catalogs.Zip(catalogs.EnumerateArray()))
            foreach (var (offer, row) in catalog.Offers.Zip(data.GetProperty("offers").EnumerateArray()))
                offer.Bind(Resolve<ShopItem>(row.GetProperty("uSKU")));
        if (used.Count != definitions.Length)
            throw new InvalidDataException("Shop contains unreferenced items.");
    }

    // DataContractJsonSerializer ignores unknown fields and late type hints and can coerce scalars to strings.
    private static void CheckContract(JsonElement value, bool isOffer)
    {
        var type = Field(value, "__type", JsonValueKind.String).GetString();
        if (!value.EnumerateObject().First().NameEquals("__type") ||
            !Item.IsUSku(Field(value, "uSKU", JsonValueKind.String).GetString()))
            throw new InvalidDataException("Expected a leading __type and a valid uSKU.");
        CheckFields(value, (isOffer, type) switch
        {
            (true, "WalletOffer:#Golfie.Economy") => ["__type", "uSKU", "catalogListingId", "window", "coins", "diamonds"],
            (true, "IapOffer:#Golfie.Economy") => ["__type", "uSKU", "catalogListingId", "window"],
            (false, "Bundle:#Golfie.Economy") => ["__type", "uSKU", "coins", "diamonds", "skins"],
            (false, "ShopItem:#Golfie.Economy" or "Skin:#Golfie.Economy") => ["__type", "uSKU"],
            _ => throw new InvalidDataException($"Unexpected shop type '{type}'.")
        });
    }

    private static void CheckFields(JsonElement value, params string[] allowed)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Expected a shop object.");
        foreach (var field in value.EnumerateObject())
            if (!allowed.Contains(field.Name))
                throw new InvalidDataException($"Unexpected shop field '{field.Name}'.");
    }

    private static JsonElement Field(JsonElement value, string name, JsonValueKind kind) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var field) && field.ValueKind == kind
            ? field : throw new InvalidDataException($"Expected {kind} field '{name}'.");
}
