#nullable enable
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Golfie.Economy;

// Each write must be durable before making the next protected Cloud Save call.
public class PurchaseDbContext(DbContextOptions options) : DbContext(options), IPurchaseLedger, IAccountClaims
{
    [Table("golfie_purchases")]
    internal sealed class Order
    {
        [Key, Column("order_hash"), MaxLength(64)] public required string Hash { get; init; }
        [Column("player_id")] public required string Player { get; init; }
        [Column("catalog_listing_id")] public required string CatalogListingId { get; init; }
        [Column("u_sku")] public required string USku { get; init; }
        [Column("rules_version")] public int Version { get; init; }
        [Column("fulfilled")] public bool Fulfilled { get; init; }
    }

    [Table("golfie_accounts")]
    private sealed class Account
    {
        [Key, Column("player_id")] public required string Player { get; init; }
        [Column("claimed_at_utc")] public DateTime ClaimedAtUtc { get; init; }
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Order>();
        model.Entity<Account>();
        model.Entity<PublishedRelease>();
    }

    private void RequireIndependentCommit()
    {
        if (Database.CurrentTransaction != null || System.Transactions.Transaction.Current != null)
            throw new InvalidOperationException("The ledger must commit independently of Cloud Save.");
    }

    // This permanent claim fences the only unconditional receipt write. A timeout must
    // never release it: Cloud Save could still finish the request after we disconnect.
    public async Task<bool> TryClaimProvisioningAsync(string playerId, CancellationToken cancellationToken = default)
    {
        RequireIndependentCommit();
        ArgumentException.ThrowIfNullOrWhiteSpace(playerId);
        return await Database.ExecuteSqlAsync($"""
            INSERT INTO golfie_accounts (player_id, claimed_at_utc)
            VALUES ({playerId}, {DateTime.UtcNow})
            ON CONFLICT (player_id) DO NOTHING
            """, cancellationToken) == 1;
    }

    public async Task<PurchaseState> ReserveAsync(string orderHash, string playerId, string catalogListingId, string uSku, int rulesVersion)
    {
        RequireIndependentCommit();
        if (!IPurchaseStore.ValidOrderHash(orderHash) || string.IsNullOrWhiteSpace(playerId) ||
            !Shop.IsListingId(catalogListingId) || !Item.IsUSku(uSku) || rulesVersion < 1)
            return PurchaseState.Rejected;

        // One parameterized statement for new orders. Only a duplicate key is recoverable.
        int inserted = await Database.ExecuteSqlAsync($"""
            INSERT INTO golfie_purchases (order_hash, player_id, catalog_listing_id, u_sku, rules_version, fulfilled)
            VALUES ({orderHash}, {playerId}, {catalogListingId}, {uSku}, {rulesVersion}, {false})
            ON CONFLICT (order_hash) DO NOTHING
            """);
        if (inserted == 1)
            return PurchaseState.Reserved;

        var order = await Set<Order>().AsNoTracking().SingleAsync(o => o.Hash == orderHash);
        if (order.Player != playerId || order.CatalogListingId != catalogListingId || order.USku != uSku || order.Version != rulesVersion)
            return PurchaseState.Rejected;
        return order.Fulfilled ? PurchaseState.Fulfilled : PurchaseState.Reserved;
    }

    public Task<bool> IsFulfilledAsync(string orderHash, string playerId, string catalogListingId, string uSku, int rulesVersion)
    {
        RequireIndependentCommit();
        return Set<Order>().AnyAsync(o => o.Hash == orderHash && o.Player == playerId &&
            o.CatalogListingId == catalogListingId && o.USku == uSku && o.Version == rulesVersion && o.Fulfilled);
    }

    public async Task CompleteAsync(string orderHash, string playerId)
    {
        RequireIndependentCommit();
        int matched = await Set<Order>().Where(o => o.Hash == orderHash && o.Player == playerId)
            .ExecuteUpdateAsync(updates => updates.SetProperty(o => o.Fulfilled, true));
        if (matched != 1)
            throw new InvalidOperationException("No matching order reservation. Reconcile before granting.");
    }
}
