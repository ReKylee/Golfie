using System.Net;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Golfie.Backend;
using Golfie.Economy;
using Golfie.Save;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

string token = Environment.GetEnvironmentVariable("GOLFIE_LOCAL_TOKEN");
if (args.Length != 1 || !Guid.TryParseExact(token, "N", out _) || !Console.IsInputRedirected)
    throw new InvalidOperationException("Start this test server from Golfie > Local Purchases in Unity.");

string directory = args[0];
// Provisional courses can grant test rewards only in this loopback process.
var catalog = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, "courses.json")));
foreach (var course in catalog["entries"].AsArray())
    if (course["verified"]?.GetValue<bool>() == false)
        course["verified"] = true;
var (rules, courses) = EconomyReader.FromJson(File.ReadAllText(Path.Combine(directory, "economy.json")),
    catalog.ToJsonString());

var payouts = new IapPayouts(rules);
var connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "orders.sqlite") };
var options = new DbContextOptionsBuilder<LocalPurchaseDbContext>().UseSqlite(connection.ToString()).Options;
using (var db = new LocalPurchaseDbContext(options))
    await db.Database.EnsureCreatedAsync();

var builder = WebApplication.CreateSlimBuilder();
builder.Configuration.Sources.Clear();
builder.Services.ConfigureHttpJsonOptions(json =>
{
    json.SerializerOptions.AllowDuplicateProperties = false;
    json.SerializerOptions.PropertyNameCaseInsensitive = false;
    json.SerializerOptions.RespectRequiredConstructorParameters = true;
    json.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    json.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(server =>
{
    server.Listen(IPAddress.Loopback, 0);
    server.Limits.MaxRequestBodySize = 4096;
});
var app = builder.Build();
app.Use(async (context, next) =>
{
    if (context.Request.Host.Host != "127.0.0.1" || context.Request.Headers["X-Golfie-Session"] != token)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    await next(context);
});

app.MapGet("/wallet/{player}", (string player, string catalogListingId = null, [Microsoft.AspNetCore.Mvc.FromQuery(Name = "uSKU")] string uSku = null) =>
{
    if (!ValidPlayer(player)) return Results.BadRequest();
    using var db = new LocalPurchaseDbContext(options);
    var store = new SqlitePurchaseStore(db, "local/test/" + player);
    if (catalogListingId == null && uSku == null)
    {
        var receipt = store.Load(SaveKeys.LastReceipt);
        return Wallet(store, true, receipt.CatalogListingId, receipt.USku);
    }
    bool canPurchase = rules.Shop.CanPurchase<IapOffer>(catalogListingId, uSku, store, DateTimeOffset.UtcNow);
    return Wallet(store, true, catalogListingId, uSku, canPurchase);
});

var fake = new LocalVerifier();
app.MapGet("/account/{player}", (string player) =>
{
    if (!ValidPlayer(player)) return Results.BadRequest();
    using var db = new LocalPurchaseDbContext(options);
    var store = new SqlitePurchaseStore(db, "local/test/" + player);
    return Results.Ok(new Account(rules.Version, store.Snapshot()));
});

app.MapPost("/commands/{player}", async (string player, Command command) =>
{
    if (!ValidPlayer(player) || !command.Request.Valid || !Proof.Valid(command.Proof))
        return Results.BadRequest();
    using var db = new LocalPurchaseDbContext(options);
    var store = new SqlitePurchaseStore(db, "local/test/" + player);
    var authority = new EconomyAuthority(rules, courses, store, fake);
    var receipt = await authority.ExecuteAsync(command.Request, command.Proof);
    return Results.Ok(new Change(receipt, store.CommittedValues));
});

app.MapPost("/redeem", async (Order order) =>
{
    if (!ValidPlayer(order.Player)) return Results.BadRequest();
    using var db = new LocalPurchaseDbContext(options);
    var store = new SqlitePurchaseStore(db, "local/test/" + order.Player);
    var purchases = new PurchaseAuthority(payouts, store, fake, fake, db);
    var result = await purchases.RedeemAsync(order.CatalogListingId, order.USku, order.Evidence, order.Proof);
    bool accepted = result is Redemption.Granted or Redemption.AlreadyGranted;
    return Wallet(new SqlitePurchaseStore(db, store.PlayerId), accepted, order.CatalogListingId, order.USku);
});

await app.StartAsync();
Console.WriteLine("Golfie local purchases ready " + new Uri(app.Urls.Single()).Port);
// Unity owns the process. Closing its input pipe also stops it on an editor crash.
await Task.Run(Console.ReadLine);
await app.StopAsync();

static bool ValidPlayer(string player) => player is { Length: > 0 and <= 64 } &&
    player.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

IResult Wallet(ISaveReader store, bool accepted, string catalogListingId, string uSku, bool canPurchase = false)
{
    var receipt = store.Load(SaveKeys.LastReceipt);
    return Results.Ok(new { accepted, canPurchase, coins = store.Load(SaveKeys.Coins),
        diamonds = store.Load(SaveKeys.Diamonds), receipt.Revision, catalogListingId, uSKU = uSku });
}

internal sealed record Command(EconomyRequest Request, string Proof);
internal sealed record Order(string Player, string CatalogListingId, [property: JsonPropertyName("uSKU")] string USku, string Evidence, string Proof);

// Deliberately forgeable. This assembly is never referenced by the player or cloud library.
internal sealed class LocalVerifier : IEconomyVerifier, IPurchaseVerifier
{
    public Task AcknowledgeAsync(VerifiedPurchase order, string evidence) => Task.CompletedTask;

    public ValueTask<bool> VerifyAsync(string requestHash, string proof) => new(requestHash == proof);

    public Task<VerifiedPurchase> VerifyAsync(string playerId, string uSku, string evidence,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Guid.TryParseExact(evidence, "N", out var order) && order != Guid.Empty
            ? new VerifiedPurchase("Local", order.ToString("N"), playerId, uSku)
            : null);
}
