using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Golfie.Backend;
using Golfie.Economy;
using Golfie.Save;
using Golfie.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

internal static class ApiChecks
{
    private sealed class CountingVerifier : IEconomyVerifier
    {
        public int Calls;

        public ValueTask<bool> VerifyAsync(string requestHash, string proof)
        {
            Calls++;
            return new(proof == "valid");
        }
    }

    public static async Task RunAsync(ReleaseProvider releases, DbContextOptions<PurchaseDbContext> options, int version)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        var services = builder.Services;
        services.AddUnityAuthentication("project", "environment");
        string token = AuthenticationChecks.UseTestIdentity(services, "project", "environment", "player");
        services.AddEconomyApi(releases);
        services.AddScoped(_ => new PurchaseDbContext(options));
        var store = new GameplayChecks.Account { Diamonds = 5 };
        using var cloud = new HttpClient(store);
        services.AddHttpContextAccessor();
        services.AddScoped(sp => new CloudSaveTransactions(cloud, "project", "environment",
            sp.GetRequiredService<IHttpContextAccessor>().HttpContext.User.Identity.Name));
        var verifier = new CountingVerifier();
        services.AddSingleton<IEconomyVerifier>(verifier);
        services.AddSingleton<IPurchaseVerifier>(new CloudSaveChecks.Billing(
            new VerifiedPurchase("Play", "order", "project/environment/player", BillingChecks.PackSku)));

        await using var app = builder.Build();
        app.MapEconomyApi(checkout: false);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single() + "/v1/") };

        var request = new EconomyRequest(Guid.NewGuid(), 0, version, EconomyAction.Buy, catalogListingId: "mixed_ball", uSku: "com.theclub.golfie.ball.02");
        var command = new { request, proof = "valid" };
        await Post("commands", command, HttpStatusCode.Unauthorized);
        http.DefaultRequestHeaders.Authorization = new("Bearer", token);
        await Post("commands", new { request, command.proof, player = "other" }, HttpStatusCode.BadRequest);
        await Post("commands", new { request = new EconomyRequest(Guid.NewGuid(), 0, version,
            EconomyAction.Win, Guid.NewGuid(), 102), proof = "" }, HttpStatusCode.BadRequest);
        await Post("account", new { proof = "invalid" }, HttpStatusCode.UnprocessableEntity);
        if (store.Reads != 0) throw new Exception("Rejected command reached Cloud Save.");

        var documents = await http.GetFromJsonAsync<JsonElement>("rules");
        if (documents.GetProperty("economy").GetProperty("version").GetInt32() != version ||
            documents.GetProperty("courses").GetProperty("entries").GetArrayLength() == 0)
            throw new Exception("Missing approved rule pair.");

        int calls = verifier.Calls;
        store.Diamonds = 4;
        var rejected = await Post("commands", command);
        if (rejected.GetProperty("receipt").GetProperty("status").GetInt32() != (int)EconomyStatus.Rejected ||
            verifier.Calls != calls) throw new Exception("Unaffordable purchase used integrity quota.");
        store.Diamonds = 5;
        var accepted = await Post("commands", command);
        var repeated = await Post("commands", command);
        if (verifier.Calls != calls + 1 || accepted.GetProperty("receipt").GetProperty("status").GetInt32() != (int)EconomyStatus.Applied ||
            accepted.GetProperty("receipt").GetProperty("uSKU").GetString() != request.USku ||
            accepted.GetProperty("receipt").GetProperty("catalogListingId").GetString() != request.CatalogListingId ||
            accepted.GetProperty("values").GetProperty(SaveKeys.ItemCount(request.USku).Name).GetInt32() != 1 ||
            repeated.GetProperty("values").ValueKind != JsonValueKind.Null ||
            repeated.GetProperty("receipt").GetProperty("revision").GetInt64() != 1)
            throw new Exception("HTTP command was lost or repeated.");

        var order = new { catalogListingId = "mixed_pack", uSKU = BillingChecks.PackSku, evidence = "order", proof = "valid" };
        var delivery = await Post("iap/redeem", order);
        if (delivery.GetProperty("outcome").GetString() != "granted" ||
            delivery.GetProperty("catalogListingId").GetString() != order.catalogListingId ||
            delivery.GetProperty("uSKU").GetString() != order.uSKU ||
            delivery.GetProperty("receipt").GetProperty("catalogListingId").GetString() != order.catalogListingId ||
            delivery.GetProperty("receipt").GetProperty("uSKU").GetString() != order.uSKU ||
            (await Post("iap/redeem", order)).GetProperty("outcome").GetString() != "already_granted" ||
            store.Receipt.Revision != 2)
            throw new Exception("Paid delivery failed with checkout closed.");
        var begin = new EconomyRequest(Guid.NewGuid(), 2, version, EconomyAction.Begin, courseId: 102);
        await Post("commands", new { request = begin, command.proof });
        var attempt = store.Receipt.Attempt;
        var win = new EconomyRequest(Guid.NewGuid(), 3, version, EconomyAction.Win, attempt.Id, 102, 5, 1, 4);
        var claim = new { request = win, command.proof };
        var won = await Post("commands", claim);
        var retry = await Post("commands", claim);
        if (won.GetProperty("values").GetProperty("eco_v2_course_102_stars").GetInt32() != 3 ||
            retry.GetProperty("values").ValueKind != JsonValueKind.Null || store.Receipt.Revision != 4)
            throw new Exception("Accepted HTTP win must pay exactly once.");
        await app.StopAsync();

        async Task<JsonElement> Post(string path, object body, HttpStatusCode expected = HttpStatusCode.OK)
        {
            using var response = await http.PostAsJsonAsync(path, body);
            if (response.StatusCode != expected || response.Headers.CacheControl?.NoStore != true)
                throw new Exception($"{path} returned {response.StatusCode}, expected {expected} and no-store.");
            return expected == HttpStatusCode.OK ? await response.Content.ReadFromJsonAsync<JsonElement>() : default;
        }
    }
}
