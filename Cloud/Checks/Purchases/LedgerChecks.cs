using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Economy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

internal static class LedgerChecks
{
    public static async Task RunAsync()
    {
        string path = Path.Combine(Path.GetTempPath(), $"golfie-{Guid.NewGuid():N}.sqlite");
        var options = new DbContextOptionsBuilder<PurchaseDbContext>().UseSqlite(
            new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()).Options;
        try
        {
            await using (var db = new PurchaseDbContext(options))
                await db.Database.EnsureCreatedAsync();
            await RunAsync(options);
        }
        finally
        {
            File.Delete(path);
        }
    }

    public static async Task RunAsync(DbContextOptions<PurchaseDbContext> options)
    {
        const string sku = BillingChecks.PackSku;
        const string account = "project/environment/account-race";
        string hash = new('A', 64);
        using var start = new Barrier(2);

        Task<(bool Claimed, PurchaseState State)> Race(string player) => Task.Run(async () =>
        {
            await using var worker = new PurchaseDbContext(options);
            if (!start.SignalAndWait(TimeSpan.FromSeconds(10)))
                throw new TimeoutException();
            bool claimed = await worker.TryClaimProvisioningAsync(account);
            if (!start.SignalAndWait(TimeSpan.FromSeconds(10)))
                throw new TimeoutException();
            return (claimed, await worker.ReserveAsync(hash, player, "mixed_pack", sku, 1));
        });

        var results = await Task.WhenAll(Race("alice"), Race("bob"));
        if (results.Count(r => r.Claimed) != 1 ||
            results.Count(r => r.State == PurchaseState.Reserved) != 1 ||
            results.Count(r => r.State == PurchaseState.Rejected) != 1)
            throw new Exception("Two workers could initialize one account or own one purchase.");

        string owner = results[0].State == PurchaseState.Reserved ? "alice" : "bob";
        await using (var db = new PurchaseDbContext(options))
        {
            if (await db.TryClaimProvisioningAsync(account) ||
                await db.ReserveAsync(hash, owner, "mixed_pack", "com.theclub.golfie.other", 1) != PurchaseState.Rejected ||
                await db.ReserveAsync(hash, owner, "mixed_pack_sale", sku, 1) != PurchaseState.Rejected ||
                await db.ReserveAsync(hash, owner, "mixed_pack", sku, 2) != PurchaseState.Rejected)
                throw new Exception("Restart lost a claim or a pinned order.");

            try
            {
                await db.CompleteAsync(hash, "other");
                throw new Exception("A different player completed the order.");
            }
            catch (InvalidOperationException) { }
            if (await db.IsFulfilledAsync(hash, owner, "mixed_pack", sku, 1) ||
                await db.ReserveAsync(hash, owner, "mixed_pack", sku, 1) != PurchaseState.Reserved)
                throw new Exception("Reservation was lost before the payout.");
            await db.CompleteAsync(hash, owner);
        }

        await using var retry = new PurchaseDbContext(options);
        await retry.CompleteAsync(hash, owner);
        if (await retry.ReserveAsync(hash, owner, "mixed_pack", sku, 1) != PurchaseState.Fulfilled)
            throw new Exception("A completed order paid twice.");
        if (!await retry.IsFulfilledAsync(hash, owner, "mixed_pack", sku, 1) ||
            await retry.IsFulfilledAsync(hash, "stranger", "mixed_pack", sku, 1) ||
            await retry.IsFulfilledAsync(hash, owner, "mixed_pack", "com.theclub.golfie.other", 1) ||
            await retry.IsFulfilledAsync(hash, owner, "mixed_pack_sale", sku, 1) ||
            await retry.IsFulfilledAsync(hash, owner, "mixed_pack", sku, 2))
            throw new Exception("Redelivery must match the original fulfilled order.");

        await VoidedOrderChecks.RunAsync(retry);
    }
}
