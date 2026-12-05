using System.Net;
using Golfie.Economy;
using Golfie.Server;
using Golfie.Backend;
using Microsoft.EntityFrameworkCore;

if (args is ["schema"])
{
    using var db = new PurchaseDbContext(new DbContextOptionsBuilder<PurchaseDbContext>().UseNpgsql().Options);
    Console.Write(db.Database.GenerateCreateScript());
    return;
}
if (args is not ([] or ["voided-orders"] or ["publish", _, _]))
    throw new ArgumentException("Expected no arguments, schema, voided-orders, or publish <directory> <version>.");

var options = Database.Options(Required("GOLFIE_DATABASE"));
string project = ProjectIdentifier("GOLFIE_PROJECT");
string environment = ProjectIdentifier("GOLFIE_ENVIRONMENT");
var releases = new ReleaseProvider($"{project}/{environment}");
await using (var db = new PurchaseDbContext(options))
{
    if (args is ["publish", var directory, var version])
    {
        var documents = await ReleaseProvider.ReadAsync(directory);
        await RemoteConfig.VerifyAsync(project, environment, Required("GOLFIE_CONFIG_KEY_ID"),
            Required("GOLFIE_CONFIG_SECRET"), int.Parse(version), documents);
        await ReleaseProvider.PublishAsync(db, releases.Scope, documents);
        return;
    }

    await releases.GetAsync(db);
}

string package = Required("GOLFIE_PLAY_PACKAGE");
using var clients = new ProviderClients(Required("GOLFIE_PLAY_SERVICE_ACCOUNT"));
var billing = new GooglePlayPurchases(clients.AndroidPublisher, package);
if (args is ["voided-orders"])
{
    try
    {
        await using var db = new PurchaseDbContext(options);
        var matches = await VoidedOrders.ReadAsync(billing, db);
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(matches));
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"Voided-order lookup failed ({error.GetType().Name}).");
        Environment.ExitCode = 1;
    }
    return;
}

var certificate = Convert.FromHexString(Required("GOLFIE_PLAY_CERT_SHA256"));
if (certificate.Length != 32)
    throw new InvalidOperationException("Invalid Play signing certificate.");
var versions = new PlayVersions(Required("GOLFIE_PLAY_VERSIONS_FILE"));
versions.Read(Environment.TickCount64);
bool checkout = bool.Parse(Environment.GetEnvironmentVariable("GOLFIE_CHECKOUT") ?? "false");
using var cloudSave = clients.CreateCloudSave(project, environment,
    Required("GOLFIE_UNITY_KEY_ID"), Required("GOLFIE_UNITY_SECRET"));

var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
builder.Configuration.Sources.Clear();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(server =>
{
    // Cloud Run terminates TLS and supplies PORT. Outside it, require a local TLS proxy.
    if (Environment.GetEnvironmentVariable("K_SERVICE") is { Length: > 0 })
        server.Listen(IPAddress.Any, int.Parse(Required("PORT")));
    else
        server.Listen(IPAddress.Loopback, 8080);
    server.AddServerHeader = false;
    server.Limits.MaxRequestBodySize = 192 * 1024;
    server.Limits.MaxConcurrentConnections = 256;
});
var services = builder.Services;
services.AddUnityAuthentication(project, environment);
services.AddScoped(_ => new PurchaseDbContext(options));
services.AddSingleton<IPurchaseVerifier>(billing);
services.AddHttpContextAccessor();
services.AddScoped(sp =>
{
    var request = sp.GetRequiredService<IHttpContextAccessor>().HttpContext!;
    return new Golfie.Save.CloudSaveTransactions(cloudSave, project, environment,
        request.User.Identity!.Name!, request.RequestAborted);
});
services.AddScoped<IEconomyVerifier>(sp => new PlayIntegrityVerifier(clients.PlayIntegrity,
    package, certificate, versions.Read(Environment.TickCount64),
    sp.GetRequiredService<IHttpContextAccessor>().HttpContext!.RequestAborted));
services.AddEconomyApi(releases);

var app = builder.Build();
app.MapEconomyApi(checkout);
await app.RunAsync();

static string Required(string key) => Environment.GetEnvironmentVariable(key) is { Length: > 0 } value
    ? value : throw new InvalidOperationException($"Missing {key}.");

static string ProjectIdentifier(string key) => Guid.TryParseExact(Required(key), "D", out var id) && id != Guid.Empty
    ? id.ToString("D") : throw new InvalidOperationException($"Invalid {key}.");
