using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Golfie.Courses;
using Golfie.Economy;

if (args.Length is 1 or > 3)
    throw new ArgumentException("Provide both economy.json and courses.json, followed by an optional digest.");

string economyJson = ExportDefaults(new Economy());
string coursesJson = ExportDefaults(CourseCatalog.CreateDefault());
// Use nonconsecutive IDs and mixed approval states to exercise catalog-based unlocks.
var fixture = JsonNode.Parse(coursesJson);
fixture["entries"][0]["id"] = 500;
fixture["entries"][1]["verified"] = true;
var mixed = EconomyReader.FromJson(economyJson, fixture.ToJsonString());
await CloudSaveChecks.RunAsync(mixed.Economy, mixed.Courses);
await IntegrityChecks.RunAsync();
await BillingChecks.RunAsync();

if (args.Length >= 2)
{
    economyJson = File.ReadAllText(args[0]);
    coursesJson = File.ReadAllText(args[1]);
}
var (rules, courses) = EconomyReader.FromJson(economyJson, coursesJson);
var root = JsonNode.Parse(economyJson);
var catalog = JsonNode.Parse(coursesJson);
var first = root["progression"]["titles"][0];
var rank = rules.Progression.Evaluate(0);
var color = first["BadgeColor"];
if (rank.Title != (string)first["Title"] || rank.BadgeColor.r != (float)color["r"] ||
    rank.BadgeColor.g != (float)color["g"] || rank.BadgeColor.b != (float)color["b"] ||
    rank.BadgeColor.a != (float)color["a"])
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
Reject(root, data => data["continues"]["diamondPrices"] = new JsonArray(1, 1));
Reject(root, data => data["winRewards"]["Album"]["StickerSlots"] = rules.WinRewards.Album.StickerSlots + 1);
Reject(root, data => data["winRewards"]["Album"]["StickersPerPage"] = 0);
Reject(root, data => data["winRewards"]["Xp"]["Completion"] = -1);
Reject(root, data => data["undo"]["WeeklyFreeUses"] = -1);
Reject(root, data => data["ads"]["ShopClaimsPerDay"] = -1);
Reject(root, data => data["progression"]["Growth"] = 0);
if (root["shop"]["offers"].AsArray().Count != 0)
{
    Reject(root, data => data["shop"]["offers"].AsArray().Add(data["shop"]["offers"][0].DeepClone()));
    Reject(root, data => data["shop"]["offers"][0]["key"] = "invalid/id");
    Reject(root, data => data["shop"]["offers"][0]["value"]["Cost"].AsObject().Remove("type"));
}

var request = new EconomyRequest(new Guid("cdce67fc-f5d0-4cbd-b0a8-53c703df730f"),
    12, rules.Version, EconomyAction.Buy, purchaseId: "club_10");
const string scope = "project/environment/player";
string hash = request.Hash(scope);
var roundTrip = JsonSerializer.Deserialize<EconomyRequest>(JsonSerializer.Serialize(request));
if (hash != roundTrip.Hash(scope) || hash == request.Hash(scope + "2") ||
    args.Length == 3 && hash != args[2])
    throw new InvalidOperationException("Command digest mismatch.");

Console.WriteLine($"Cloud Save, Play Integrity, Google Play Billing and rules v{rules.Version} checks passed. Digest: {hash}");

void Reject(JsonNode source, Action<JsonNode> change, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(change))] string test = "")
{
    var invalid = source.DeepClone();
    change(invalid);
    try
    {
        EconomyReader.FromJson(source == root ? invalid.ToJsonString() : economyJson,
            source == catalog ? invalid.ToJsonString() : coursesJson);
    }
    catch (Exception e) when (e is InvalidDataException or SerializationException or JsonException) { return; }
    throw new InvalidOperationException($"Accepted invalid economy data from {test}.");
}

static string ExportDefaults<T>(T value)
{
    using var stream = new MemoryStream();
    new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
    // Unity uses lowercase names for the two members of each dictionary entry.
    return Encoding.UTF8.GetString(stream.ToArray()).Replace("\"Key\":", "\"key\":").Replace("\"Value\":", "\"value\":");
}
