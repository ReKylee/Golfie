using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Golfie.Economy;

var rules = new Economy();
await CloudSaveChecks.RunAsync(rules);
await IntegrityChecks.RunAsync();
await BillingChecks.RunAsync();

string json = args.Length > 0 ? File.ReadAllText(args[0]) : ExportDefaults(rules);
rules = EconomyReader.FromJson(json);
var root = JsonNode.Parse(json);
var first = root["progression"]["titles"][0];
var rank = rules.Progression.Evaluate(0);
var color = first["BadgeColor"];
if (rank.Title != (string)first["Title"] || rank.BadgeColor.r != (float)color["r"] ||
    rank.BadgeColor.g != (float)color["g"] || rank.BadgeColor.b != (float)color["b"] ||
    rank.BadgeColor.a != (float)color["a"])
    throw new InvalidOperationException("Rank did not match the Unity export.");

Reject(data => data.AsObject().Remove("coursesVerified"));
Reject(data => data["version"] = 0);
Reject(data => data["continues"]["diamondPrices"] = new JsonArray(1, 1));
Reject(data => data["winRewards"]["Album"]["StickersPerPage"] = 0);
Reject(data => data["winRewards"]["Xp"]["Completion"] = -1);
Reject(data => data["undo"]["WeeklyFreeUses"] = -1);
Reject(data => data["ads"]["ShopClaimsPerDay"] = -1);
Reject(data => data["progression"]["Growth"] = 0);
if (root["shop"]["offers"].AsArray().Count != 0)
{
    Reject(data => data["shop"]["offers"].AsArray().Add(data["shop"]["offers"][0].DeepClone()));
    Reject(data => data["shop"]["offers"][0]["key"] = "invalid/id");
    Reject(data => data["shop"]["offers"][0]["value"]["Cost"].AsObject().Remove("type"));
}

var request = new EconomyRequest(new Guid("cdce67fc-f5d0-4cbd-b0a8-53c703df730f"),
    12, rules.Version, EconomyAction.Buy, purchaseId: "club_10");
const string scope = "project/environment/player";
string hash = request.Hash(scope);
var roundTrip = JsonSerializer.Deserialize<EconomyRequest>(JsonSerializer.Serialize(request));
if (hash != roundTrip.Hash(scope) || hash == request.Hash(scope + "2") ||
    args.Length > 1 && hash != args[1])
    throw new InvalidOperationException("Command digest mismatch.");

Console.WriteLine($"Cloud Save, Play Integrity, Google Play Billing and rules v{rules.Version} checks passed. Digest: {hash}");

void Reject(Action<JsonNode> change, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(change))] string test = "")
{
    var invalid = root.DeepClone();
    change(invalid);
    try { EconomyReader.FromJson(invalid.ToJsonString()); }
    catch (Exception e) when (e is InvalidDataException or SerializationException or JsonException) { return; }
    throw new InvalidOperationException($"Accepted invalid economy data from {test}.");
}

static string ExportDefaults(Economy economy)
{
    using var stream = new MemoryStream();
    new DataContractJsonSerializer(typeof(Economy)).WriteObject(stream, economy);
    // Unity uses lowercase names for the two members of each dictionary entry.
    return Encoding.UTF8.GetString(stream.ToArray()).Replace("\"Key\":", "\"key\":").Replace("\"Value\":", "\"value\":");
}
