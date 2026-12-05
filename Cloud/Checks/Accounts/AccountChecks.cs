using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Economy;
using Golfie.Save;
using Microsoft.EntityFrameworkCore;

internal static class AccountChecks
{
    private sealed class Service : HttpMessageHandler
    {
        public bool Provisioned, Partial, More, Changed;
        public int Writes, Reads;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri;
            Require(uri.Host == "cloud-save.services.api.unity.com" && uri.AbsolutePath.EndsWith("/player/protected/items"));
            if (request.Method == HttpMethod.Post)
            {
                Writes++;
                var body = JsonSerializer.Deserialize<JsonElement>(await request.Content.ReadAsStringAsync(cancellationToken));
                Require(!Provisioned && body.GetProperty("key").GetString() == SaveKeys.LastReceipt.Name &&
                    body.GetProperty("value").Deserialize<EconomyReceipt>().Equals(default(EconomyReceipt)));
                // The client doesn't know if this write will arrive or if it was lost.
                throw new HttpRequestException("Connection interrupted.");
            }

            Reads++;
            var coins = new { key = SaveKeys.Coins.Name, value = 12 };
            var marker = new { key = "eco_last_purchase", value = "internal" };
            var head = new { key = SaveKeys.LastReceipt.Name, value = default(EconomyReceipt), writeLock = "a" };
            if (!Provisioned)
                return Page(Partial ? [coins] : []);
            return uri.Query switch
            {
                "" when !More => Page([marker, coins, head]),
                "" => Page([marker, coins], true),
                "?keys=eco_v2_receipt" => Page([head]),
                "?after=eco_v2_coins" => Page([head with { writeLock = Changed ? "b" : "a" }], true),
                "?after=eco_v2_receipt" => Page([new { key = SaveKeys.Experience.Name, value = 8 }]),
                _ => throw new Exception("Unexpected snapshot cursor.")
            };
        }

        private static HttpResponseMessage Page(object[] results, bool more = false) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                results, links = new { next = more ? "https://attacker.invalid/" : null }
            }))
        };
    }

    public static async Task RunAsync()
    {
        await using var ledger = new PurchaseDbContext(new DbContextOptionsBuilder().UseSqlite("Data Source=:memory:").Options);
        await ledger.Database.OpenConnectionAsync();
        await ledger.Database.EnsureCreatedAsync();
        var service = new Service();
        using var http = new HttpClient(service);
        var account = new CloudSaveTransactions(http, "project", "environment", "player");
        Require(await account.ReadSnapshotAsync() == null && service.Writes == 0);
        service.Partial = true;
        try { await account.OpenAccountAsync(ledger); throw new Exception("Partial account reset."); }
        catch (InvalidDataException) { }
        service.Partial = false;
        try { await account.OpenAccountAsync(ledger); throw new Exception("Unconfirmed initialization succeeded."); }
        catch (HttpRequestException) { }
        try { await account.OpenAccountAsync(ledger); throw new Exception("Retried an unconditional write."); }
        catch (IOException) { }
        Require(service.Writes == 1);

        service.Provisioned = true;
        int reads = service.Reads;
        var snapshot = await account.OpenAccountAsync(ledger);
        Require(service.Reads == reads + 1 && service.Writes == 1 && snapshot.Values.Count == 1 &&
            snapshot.Values[SaveKeys.Coins.Name] == 12);
        service.More = true;
        snapshot = await account.ReadSnapshotAsync();
        Require(snapshot.Values.Count == 2 && snapshot.Values[SaveKeys.Experience.Name] == 8);
        service.Changed = true;
        try { await account.ReadSnapshotAsync(); throw new Exception("Mixed revisions returned."); }
        catch (IOException) { }
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new Exception("Protected account check failed.");
    }
}
