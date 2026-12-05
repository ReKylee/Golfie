using System;
using System.IO;
using System.Runtime.Serialization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Golfie.Courses;
using Golfie.Economy;

try
{
    await RunChecksAsync(args);
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Economy checks failed: {error}");
    return 1;
}

static JsonNode ExportDefaults<T>(T value)
{
    using var stream = new MemoryStream();
    new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
    stream.Position = 0;
    return JsonNode.Parse(stream);
}

static async Task RunChecksAsync(string[] args)
{
    if (args.Length is 1 or > 3)
        throw new ArgumentException("Provide both economy.json and courses.json, followed by an optional digest.");

    // Small synthetic terms keep transaction checks independent of shipped tuning.
    var sample = JsonNode.Parse("""
        {
          "version":2, "shop":{"catalogs":[],"items":[]},
          "winRewards":{
            "Xp":{"Completion":1,"AdditionalStar":0,"FirstCompletion":0,"NewSticker":0},
            "Coins":{"OneStar":{"type":0,"amount":1},"TwoStars":{"type":0,"amount":2},
                     "ThreeStars":{"type":0,"amount":3},"PerPickup":{"type":0,"amount":1}},
            "Album":{"StickerSlots":11,"StickersPerPage":2,"DiamondsPerPage":{"type":1,"amount":1}}
          },
          "dailyGifts":[{"coins":{"type":0,"amount":50},"diamonds":{"type":1,"amount":0}}],
          "undo":{"uSKU":"com.theclub.golfie.undo","Price":{"type":0,"amount":2},"InitialFreeUses":0,"WeeklyFreeUses":0},
          "holeMagnet":{"uSKU":"com.theclub.golfie.magnet","Price":{"type":0,"amount":4},"InitialFreeUses":0,"WeeklyFreeUses":0},
          "continues":{"uSKU":"com.theclub.golfie.continue","ExtraMoves":2,"prices":[{"type":1,"amount":1}]},
          "club":{"uSKU":"com.theclub.golfie.club","BaseCost":{"type":0,"amount":8},"Growth":1,"PortalTier":0,
                  "WindFieldTier":0,"GoldTier":0,"tiers":[{"LengthMultiplier":2,"Bounces":1}]},
          "progression":{"InitialRequirement":2,"Growth":1,"MaximumRequirement":5,
                         "titles":[{"Title":"Test","BadgeColor":{"r":0,"g":1,"b":0,"a":1}}]},
          "ads":{"ShopReward":{"type":1,"amount":1},"ShopClaimsPerDay":0,"UndosPerDay":0,"WinDoublesPerDay":0,
                 "GiftDoublesPerDay":0,"InterstitialsPerDay":0,"MinimumWins":0,"MinimumInstallDays":0,
                 "LevelsBetweenAds":0,"SecondsBetweenAds":0,"AdFreeDaysAfterPurchase":0}
        }
        """);
    var retired = sample.DeepClone();
    const int starterBall = 0, mixedBall = 1, mixedPack = 2, otherPack = 3;
    var core = ExportDefaults(new ShopCatalog());
    sample["shop"]["catalogs"].AsArray().Add(core);
    sample["shop"]["items"] = JsonNode.Parse("""
        [{"__type":"ShopItem:#Golfie.Economy","uSKU":"com.theclub.golfie.ball.01"},
         {"__type":"Skin:#Golfie.Economy","uSKU":"com.theclub.golfie.ball.02"},
         {"__type":"Bundle:#Golfie.Economy","uSKU":"com.theclub.golfie.mixed.pack","coins":{"type":0,"amount":1250},"diamonds":{"type":1,"amount":5},"skins":[]},
         {"__type":"Bundle:#Golfie.Economy","uSKU":"com.theclub.golfie.other","coins":{"type":0,"amount":1250},"diamonds":{"type":1,"amount":5},"skins":[]},
         {"__type":"Skin:#Golfie.Economy","uSKU":"com.theclub.golfie.premium.skin"}]
        """);
    core["offers"] = JsonNode.Parse("""
        [{"__type":"WalletOffer:#Golfie.Economy","catalogListingId":"ball_01","uSKU":"com.theclub.golfie.ball.01","coins":{"type":0,"amount":20},"diamonds":{"type":1,"amount":0}},
         {"__type":"WalletOffer:#Golfie.Economy","catalogListingId":"mixed_ball","uSKU":"com.theclub.golfie.ball.02","coins":{"type":0,"amount":20},"diamonds":{"type":1,"amount":5}},
         {"__type":"IapOffer:#Golfie.Economy","catalogListingId":"mixed_pack","uSKU":"com.theclub.golfie.mixed.pack"},
         {"__type":"IapOffer:#Golfie.Economy","catalogListingId":"other","uSKU":"com.theclub.golfie.other"},
         {"__type":"IapOffer:#Golfie.Economy","catalogListingId":"mixed_pack_sale","uSKU":"com.theclub.golfie.mixed.pack"},
         {"__type":"IapOffer:#Golfie.Economy","catalogListingId":"premium_skin","uSKU":"com.theclub.golfie.premium.skin"}]
        """);
    foreach (var offer in core["offers"].AsArray())
        offer["window"] = core["window"].DeepClone();
    const int sale = 4, premiumSkin = 5;
    core["offers"][mixedPack]["window"]["start"] = (int)SaleStart.Closed;
    core["offers"][sale]["window"]["start"] = (int)SaleStart.Closed;
    var other = core["offers"][otherPack]["window"];
    other["start"] = (int)SaleStart.FirstWin;
    other["courseId"] = 103;
    other["hours"] = 1;
    string economyJson = sample.ToJsonString();
    string coursesJson = ExportDefaults(CourseCatalog.CreateDefault()).ToJsonString();
    // Use nonconsecutive IDs and mixed approval states to exercise catalog-based unlocks.
    var fixture = JsonNode.Parse(coursesJson);
    fixture["entries"][0]["id"] = 500;
    fixture["entries"][1]["verified"] = true;
    fixture["entries"][1]["availableCoinPickups"] = 1;
    var mixed = EconomyReader.FromJson(economyJson, fixture.ToJsonString());
    await GameplayChecks.RunAsync(mixed.Economy, mixed.Courses);
    var paid = await BillingChecks.RunAsync();
    // The second approved release delists every offer.
    retired["version"] = mixed.Economy.Version + 1;
    var latest = EconomyReader.FromJson(retired.ToJsonString(), fixture.ToJsonString()).Economy;
    await CloudSaveChecks.RunAsync(mixed.Economy, mixed.Courses, paid, new IapPayouts(latest, mixed.Economy));
    await IntegrityChecks.RunAsync();
    await LedgerChecks.RunAsync();
    await AuthenticationChecks.RunAsync();
    await ProviderChecks.RunAsync();
    await RemoteConfigChecks.RunAsync();
    await PostgresChecks.RunAsync(economyJson, fixture.ToJsonString(), retired.ToJsonString());
    await ReleaseChecks.RunAsync(economyJson, fixture.ToJsonString(), retired.ToJsonString());

    if (args.Length >= 2)
    {
        economyJson = File.ReadAllText(args[0]);
        coursesJson = File.ReadAllText(args[1]);
    }
    var (rules, courses) = EconomyReader.FromJson(economyJson, coursesJson);
    Golfie.Save.CloudSaveTransactions.Validate(rules);
    var root = JsonNode.Parse(economyJson);
    var catalog = JsonNode.Parse(coursesJson);
    if (rules.Progression.Evaluate(0).Title != (string)root["progression"]["titles"][0]["Title"])
        throw new InvalidOperationException("Rank did not match the Unity export.");

    Reject(catalog, data => data["entries"][0].AsObject().Remove("verified"));
    Reject(catalog, data => data["entries"][0]["id"] = 0);
    if (courses.Count > 1)
    {
        Reject(catalog, data => data["entries"][1]["id"] = courses[0].Id);
        Reject(catalog, data => data["entries"][1]["address"] = courses[0].Address);
    }
    Reject(root, data => data["version"] = 0);
    Reject(root, data => data["dailyGifts"] = new JsonArray());
    var singleDay = root.DeepClone();
    singleDay["dailyGifts"] = new JsonArray(root["dailyGifts"][0].DeepClone());
    if (EconomyReader.FromJson(singleDay.ToJsonString(), coursesJson).Economy.DailyGifts.Length != 1)
        throw new InvalidOperationException("The one-day gift schedule did not load.");
    Reject(root, data => data["dailyGifts"][0]["diamonds"]["type"] = 0);
    Reject(root, data => data["continues"]["prices"].AsArray().Add(data["continues"]["prices"][0].DeepClone()));
    Reject(root, data => data["continues"]["prices"][0]["type"] = 0);
    Reject(root, data => data["club"]["BaseCost"]["type"] = 1);
    Reject(root, data => data["winRewards"]["Album"]["StickerSlots"] = rules.WinRewards.Album.StickerSlots + 1);
    Reject(root, data => data["winRewards"]["Album"]["StickersPerPage"] = 0);
    Reject(root, data => data["winRewards"]["Xp"]["Completion"] = -1);
    Reject(root, data => data["undo"]["WeeklyFreeUses"] = -1);
    Reject(root, data => data["ads"]["ShopClaimsPerDay"] = -1);
    Reject(root, data => data["progression"]["Growth"] = 0);
    static JsonArray Items(JsonNode rules) => rules["shop"]["items"].AsArray();
    static JsonArray Offers(JsonNode rules) => rules["shop"]["catalogs"][0]["offers"].AsArray();
    root = sample;
    coursesJson = fixture.ToJsonString();
    foreach (var key in new[] { "undo", "holeMagnet", "continues", "club" })
    {
        Reject(root, data => data[key] = null);
        Reject(root, data => data[key].AsObject().Remove("uSKU"));
        Reject(root, data => data[key]["uSKU"] = "invalid/id");
        Reject(root, data => data[key]["uSKU"] = 7);
    }
    Reject(root, data => data["undo"]["uSKU"] = (string)data["club"]["uSKU"]);
    Reject(root, data => data["club"]["uSKU"] = BillingChecks.PackSku);
    Reject(root, data => data["shop"]["catalogs"][0]["offers"] = new JsonObject());
    Reject(root, data => data["shop"]["catalogs"][0]["window"]["start"] = (int)SaleStart.FirstWin);
    Reject(root, data => Offers(data)[mixedPack].AsObject().Remove("window"));
    Reject(root, data => Offers(data)[mixedPack]["window"].AsObject().Remove("start"));
    Reject(root, data => Offers(data)[mixedPack]["window"]["startUtc"] = "2026-02-30 04:15");
    Reject(root, data => data["shop"]["catalogs"].AsArray().Add(data["shop"]["catalogs"][0].DeepClone()));
    Reject(root, data => Offers(data)[starterBall].AsObject().Remove("uSKU"));
    Reject(root, data => Offers(data)[starterBall]["uSKU"] = "invalid/id");
    Reject(root, data => Offers(data)[starterBall]["uSKU"] = "com.theclub.golfie.missing");
    Reject(root, data => Offers(data)[starterBall]["uSKU"] = true);
    Reject(root, data => Offers(data)[starterBall]["item"] = Items(data)[starterBall].DeepClone());
    Reject(root, data => Offers(data)[starterBall]["id"] = "ambiguous");
    Reject(root, data => Offers(data)[starterBall]["catalogListingId"] = "invalid/id");
    Reject(root, data => Offers(data)[mixedPack]["catalogListingId"] = "ball_01");
    Reject(root, data => Offers(data)[starterBall].AsObject().Remove("catalogListingId"));
    Reject(root, data => Offers(data)[mixedPack]["catalogListingId"] = "");
    Reject(root, data => Offers(data)[mixedPack]["catalogListingId"] = true);
    Reject(root, data => Offers(data)[starterBall].AsObject().Remove("__type"));
    Reject(root, data => Offers(data)[mixedPack]["__type"] = "Unknown:#Golfie.Economy");
    Reject(root, data => Offers(data)[mixedPack]["coins"] = Offers(data)[starterBall]["coins"].DeepClone());
    Reject(root, data => Offers(data)[mixedPack]["diamonds"] = Offers(data)[starterBall]["diamonds"].DeepClone());
    Reject(root, data => Offers(data)[mixedBall].AsObject().Remove("diamonds"));
    Reject(root, data => Offers(data)[mixedBall]["diamonds"]["type"] = 0);
    Reject(root, data => Offers(data)[mixedBall]["diamonds"]["amount"] = -1);
    Reject(root, data => Offers(data)[starterBall]["coins"]["amount"] = 0);
    Reject(root, data => Offers(data)[starterBall]["coins"]["type"] = 2);
    Reject(root, data => Offers(data)[starterBall]["coins"].AsObject().Remove("type"));
    Reject(root, data => Offers(data)[starterBall]["uSKU"] = BillingChecks.PackSku);
    Reject(root, data => data["shop"].AsObject().Remove("items"));
    Reject(root, data => Offers(data).RemoveAt(premiumSkin));
    Reject(root, data => Items(data)[starterBall].AsObject().Remove("__type"));
    Reject(root, data => Items(data)[starterBall]["__type"] = "Item:#Golfie.Economy");
    Reject(root, data =>
    {
        var bundle = Items(data)[mixedPack].AsObject();
        bundle.Remove("__type");
        bundle["__type"] = "Bundle:#Golfie.Economy";
    });
    Reject(root, data => Items(data)[starterBall].AsObject().Remove("uSKU"));
    Reject(root, data => Items(data)[starterBall]["uSKU"] = "invalid/id");
    Reject(root, data => Items(data)[starterBall]["uSKU"] = 17);
    Reject(root, data => Items(data).Add(Items(data)[starterBall].DeepClone()));
    Reject(root, data =>
    {
        var conflicting = Items(data)[mixedPack].DeepClone();
        conflicting["coins"]["amount"] = 7;
        Items(data).Add(conflicting);
    });
    Reject(root, data => Items(data)[mixedPack].AsObject().Remove("coins"));
    Reject(root, data => Items(data)[mixedPack].AsObject().Remove("diamonds"));
    Reject(root, data => Items(data)[mixedPack]["coins"]["amount"] = -1);
    Reject(root, data => Items(data)[mixedPack]["diamonds"]["type"] = 0);
    Reject(root, data => Items(data)[mixedPack].AsObject().Remove("skins"));
    Reject(root, data => Items(data)[mixedPack]["skins"].AsArray().Add("com.theclub.golfie.missing"));
    Reject(root, data => Items(data)[mixedPack]["skins"].AsArray().Add("com.theclub.golfie.other"));
    Reject(root, data => Items(data)[mixedPack]["skins"].AsArray().Add(Items(data)[starterBall].DeepClone()));

    var shared = sample.DeepClone();
    Items(shared)[mixedPack]["skins"].AsArray().Add("com.theclub.golfie.premium.skin");
    Items(shared)[otherPack]["skins"].AsArray().Add("com.theclub.golfie.premium.skin");
    var resolved = EconomyReader.FromJson(shared.ToJsonString(), coursesJson).Economy.Shop.Catalogs[0].Offers;
    if (!ReferenceEquals(resolved[mixedPack].Item, resolved[sale].Item) ||
        !ReferenceEquals(((Bundle)resolved[mixedPack].Item).Skins[0], resolved[premiumSkin].Item) ||
        !ReferenceEquals(((Bundle)resolved[otherPack].Item).Skins[0], resolved[premiumSkin].Item))
        throw new InvalidOperationException("Offers and bundles must share the same item instances.");

    var changed = sample.DeepClone();
    changed["version"] = mixed.Economy.Version + 1;
    var scheduled = changed["shop"]["catalogs"][0]["window"];
    scheduled["start"] = (int)SaleStart.Scheduled;
    scheduled["startUtc"] = "2026-12-07 00:30";
    scheduled["hours"] = 1;
    Items(changed)[mixedPack]["coins"]["amount"] = 1;
    var newRelease = EconomyReader.FromJson(changed.ToJsonString(), fixture.ToJsonString()).Economy;
    if (newRelease.Shop.Catalogs[0].Window.StartUtc != new DateTimeOffset(2026, 12, 7, 0, 30, 0, TimeSpan.Zero))
        throw new InvalidOperationException("Published UTC sale date changed during import.");
    try
    {
        _ = new IapPayouts(mixed.Economy, newRelease);
        throw new InvalidOperationException("Accepted a changed grant for a published SKU.");
    }
    catch (InvalidDataException) { }

    var request = new EconomyRequest(new Guid("cdce67fc-f5d0-4cbd-b0a8-53c703df730f"),
        12, rules.Version, EconomyAction.Buy, catalogListingId: "club_10", uSku: "com.theclub.golfie.club.10");
    const string scope = "project/environment/player";
    string hash = request.Hash(scope);
    var roundTrip = JsonSerializer.Deserialize<EconomyRequest>(JsonSerializer.Serialize(request));
    if (hash != roundTrip.Hash(scope) || hash == request.Hash(scope + "2") ||
        rules.Version == 2 && hash != "aqUpUazr5McxEWV-2Bpcr76YlJn8XvnadcdLA6N8qCQ" ||
        args.Length == 3 && hash != args[2])
        throw new InvalidOperationException("Command digest mismatch.");

    Console.WriteLine($"HTTP API, authentication, SQLite, releases, Cloud Save, Play Integrity, Google Play Billing and rules v{rules.Version} checks passed. Digest: {hash}");

    void Reject(JsonNode source, Action<JsonNode> change, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(change))] string test = "")
    {
        var invalid = source.DeepClone();
        change(invalid);
        try
        {
            if (source["entries"] is JsonArray)
                EconomyReader.FromJson(economyJson, invalid.ToJsonString());
            else
                EconomyReader.FromJson(invalid.ToJsonString(), coursesJson);
        }
        catch (Exception e) when (e is InvalidDataException or SerializationException or JsonException) { return; }
        throw new InvalidOperationException($"Accepted invalid economy data from {test}.");
    }
}
