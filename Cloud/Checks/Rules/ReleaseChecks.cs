using System;
using System.Data.Common;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Golfie.Backend;
using Golfie.Economy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

internal static class ReleaseChecks
{
    public static async Task RunAsync(string economyJson, string coursesJson, string retiredJson)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var connection = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory.FullName, "ledger.sqlite"), Pooling = false
            };
            var options = new DbContextOptionsBuilder<PurchaseDbContext>().UseSqlite(connection.ToString()).Options;
            using (var db = new PurchaseDbContext(options))
                await db.Database.EnsureCreatedAsync();
            await RunAsync(options, economyJson, coursesJson, retiredJson);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    public static async Task RunAsync(DbContextOptions<PurchaseDbContext> options,
        string economyJson, string coursesJson, string retiredJson)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            const string scope = "project/environment";
            var provider = new ReleaseProvider(scope);
            var replica = new ReleaseProvider(scope);
            File.WriteAllText(Path.Combine(directory.FullName, "courses.json"), coursesJson);
            async Task Publish(string economy, string target = scope)
            {
                File.WriteAllText(Path.Combine(directory.FullName, "economy.json"), economy);
                using var db = new PurchaseDbContext(options);
                await ReleaseProvider.PublishAsync(db, target, await ReleaseProvider.ReadAsync(directory.FullName));
            }
            async Task<Releases> Load(ReleaseProvider worker)
            {
                using var db = new PurchaseDbContext(options);
                return await worker.GetAsync(db);
            }

            await Reject(Load(provider));
            await Reject(Publish(economyJson.PadRight(1024 * 1024 + 1)));
            await Publish(economyJson);
            var initial = await Load(provider);
            await Load(replica);
            int first = initial.Current.Economy.Version;
            await ApiChecks.RunAsync(provider, options, first);
            await Reject(Publish(economyJson + " "));
            await Reject(Publish(economyJson, "project/other"));
            await Reject(Load(new ReleaseProvider("project/other")));
            await Publish(retiredJson);
            await Publish(retiredJson);
            int latest = (int)JsonNode.Parse(retiredJson)["version"];
            await Reject(Publish(economyJson));
            var active = await Task.WhenAll(Load(provider), Load(provider), Load(replica));
            if (active[0] != active[1] || active[0].CurrentJson != (retiredJson, coursesJson) ||
                active[2].CurrentJson != active[0].CurrentJson || initial.Current.Economy.Version != first)
                throw new InvalidOperationException("Replicas lost a release change or replaced terms already in use.");

            // Recycle a delisted SKU with a different grant. Failed publication must leave the archive intact.
            var changed = JsonNode.Parse(economyJson);
            changed["version"] = latest + 1;
            var offers = changed["shop"]["catalogs"][0]["offers"].AsArray();
            var items = changed["shop"]["items"].AsArray();
            offers[2]["uSKU"] = "com.theclub.golfie.other";
            await Reject(Publish(changed.ToJsonString()));
            offers[2]["uSKU"] = BillingChecks.PackSku;
            items[2]["coins"]["amount"] = 100;
            await Reject(Publish(changed.ToJsonString()));

            var restarted = await Load(new ReleaseProvider(scope));
            int Version(EconomyAction action) => restarted.For(new EconomyRequest(Guid.NewGuid(), 1, first, action)).Economy.Version;
            if (Version(EconomyAction.Win) != first || Version(EconomyAction.OfflineWin) != first ||
                Version(EconomyAction.PrepareOffline) != latest || Version(EconomyAction.Buy) != latest ||
                Version(EconomyAction.Begin) != latest || !restarted.Payouts.TryGet("mixed_pack", BillingChecks.PackSku, out var payout) ||
                payout.Version != first || ((Bundle)payout.Item).Coins.Amount != 1250)
                throw new InvalidOperationException("Restart lost the published purchase or attempt terms.");

            // Two balances, the receipt and recovery marker leave room for 16 skin grants.
            var listing = offers[2].DeepClone();
            var pack = items[2].DeepClone();
            offers.Clear();
            items.Clear();
            offers.Add(listing);
            items.Add(pack);
            listing["catalogListingId"] = "large_pack";
            listing["uSKU"] = "com.theclub.golfie.large.pack";
            pack["uSKU"] = "com.theclub.golfie.large.pack";
            var skins = pack["skins"].AsArray();
            for (int i = 0; i < 17; i++)
            {
                var sku = $"com.theclub.golfie.ball.{i}";
                skins.Add(sku);
                items.Add(new JsonObject { ["__type"] = "Skin:#Golfie.Economy", ["uSKU"] = sku });
            }
            await Reject(Publish(changed.ToJsonString()));
            skins.RemoveAt(16);
            items.RemoveAt(items.Count - 1);
            await Publish(changed.ToJsonString());

            // Different versions compete to define the same new SKU. A unique version key alone cannot prevent both inserts.
            listing["catalogListingId"] = "competing_pack";
            listing["uSKU"] = "com.theclub.golfie.competing.pack";
            pack["uSKU"] = "com.theclub.golfie.competing.pack";
            async Task<bool> Compete(int version)
            {
                var candidate = changed.DeepClone();
                candidate["version"] = version;
                candidate["shop"]["items"][0]["coins"]["amount"] = version;
                string path = directory.CreateSubdirectory($"v{version}").FullName;
                File.WriteAllText(Path.Combine(path, "economy.json"), candidate.ToJsonString());
                File.WriteAllText(Path.Combine(path, "courses.json"), coursesJson);
                using var db = new PurchaseDbContext(options);
                try
                {
                    await ReleaseProvider.PublishAsync(db, scope, await ReleaseProvider.ReadAsync(path));
                    return true;
                }
                catch (InvalidDataException) { return false; }
                catch (Exception error) when (error.GetBaseException() is DbException { SqlState: "40001" }) { return false; }
            }

            bool[] wins = await Task.WhenAll(Compete(latest + 2), Compete(latest + 3));
            if (wins[0] == wins[1] || (await Load(provider)).Current.Economy.Version != latest + (wins[0] ? 2 : 3))
                throw new InvalidOperationException("Competing publishers must activate exactly one payout.");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static async Task Reject(Task operation)
    {
        try
        {
            await operation;
            throw new InvalidOperationException("Accepted incompatible rules.");
        }
        catch (InvalidDataException) { }
    }
}
