using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Golfie.Economy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static Golfie.Economy.IPurchaseStore;
using static Golfie.Save.SaveKeys;

namespace Golfie.Save;

internal sealed class LocalPurchaseDbContext(DbContextOptions<LocalPurchaseDbContext> options) : PurchaseDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        var progress = model.Entity<LocalProgress>();
        progress.ToTable("local_progress");
        progress.HasKey(row => new { row.PlayerId, row.Key });
        progress.Property(row => row.PlayerId).HasColumnName("player_id");
        progress.Property(row => row.Key).HasColumnName("key");
        progress.Property(row => row.Value).HasColumnName("value").IsRequired().IsConcurrencyToken();
    }
}

internal sealed class LocalProgress
{
    public string PlayerId { get; set; }
    public string Key { get; set; }
    public string Value { get; set; }
}

internal sealed class SqlitePurchaseStore(LocalPurchaseDbContext db, string playerId) : IPurchaseStore, ITransactionStore
{
    public string PlayerId { get; } = playerId;
    public IReadOnlyDictionary<string, int> CommittedValues { get; private set; }
    private Dictionary<string, string> _snapshot;

    private void Refresh()
    {
        var values = db.Set<LocalProgress>().AsNoTracking().Where(row => row.PlayerId == PlayerId)
            .ToDictionary(row => row.Key, row => row.Value);
        if (values.Count > 0)
        {
            if (!values.TryGetValue(LastReceipt.Name, out var encoded))
                throw new InvalidDataException("Missing local receipt.");
            var receipt = JsonSerializer.Deserialize<EconomyReceipt>(encoded);
            string marker = values.GetValueOrDefault(LastPurchase);
            if (receipt.Revision < 1 || receipt.Status != EconomyStatus.Applied ||
                receipt.RequestId == Guid.Empty || string.IsNullOrEmpty(receipt.RequestHash) ||
                marker != null && !ValidOrderHash(marker) ||
                receipt.Action == EconomyAction.Redeem && receipt.RequestHash != marker)
                throw new InvalidDataException("Invalid local receipt or purchase marker.");
        }
        _snapshot = values;
    }

    public ConfirmedSnapshot Snapshot()
    {
        var receipt = Load(LastReceipt);
        var values = _snapshot.Where(pair => pair.Key != LastReceipt.Name && pair.Key.StartsWith(Prefix, StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key, pair => JsonSerializer.Deserialize<int>(pair.Value));
        return new ConfirmedSnapshot(receipt, values);
    }

    public T Load<T>(SaveKey<T> key) where T : notnull
    {
        if (_snapshot == null)
            Refresh();
        return _snapshot.TryGetValue(key.Name, out var value) ? JsonSerializer.Deserialize<T>(value) : key.DefaultValue;
    }

    Task<string> IPurchaseStore.PreparePurchaseAsync(ShopItem item)
    {
        Refresh();
        return Task.FromResult(_snapshot.GetValueOrDefault(LastPurchase));
    }

    ValueTask<bool> IPurchaseStore.CommitPurchaseAsync(EconomyReceipt receipt,
        IReadOnlyDictionary<ProgressKey<int>, int> changes, string orderHash)
    {
        if (receipt.Action != EconomyAction.Redeem || receipt.RequestHash != orderHash || !ValidOrderHash(orderHash))
            throw new ArgumentException("Expected a purchase receipt with the verified order hash.", nameof(receipt));
        return CommitAsync(checked(receipt.Revision - 1), receipt, changes, orderHash);
    }

    public ValueTask<bool> TryCommitAsync(long expectedRevision, EconomyReceipt receipt,
        IReadOnlyDictionary<ProgressKey<int>, int> changes)
    {
        if (receipt.Action == EconomyAction.Redeem)
            throw new ArgumentException("Store purchases require an order marker.", nameof(receipt));
        return CommitAsync(expectedRevision, receipt, changes, null);
    }

    private async ValueTask<bool> CommitAsync(long expectedRevision, EconomyReceipt receipt,
        IReadOnlyDictionary<ProgressKey<int>, int> changes, string orderHash)
    {
        if (Load(LastReceipt).Revision != expectedRevision)
            return false;
        if (receipt.Status != EconomyStatus.Applied || receipt.RequestId == Guid.Empty ||
            string.IsNullOrEmpty(receipt.RequestHash) || receipt.Revision != checked(expectedRevision + 1))
            throw new ArgumentException("Expected the next local receipt.", nameof(receipt));

        void Stage(string key, string value)
        {
            var row = new LocalProgress { PlayerId = PlayerId, Key = key, Value = value };
            if (_snapshot.TryGetValue(key, out var previous))
                db.Attach(row).Property(p => p.Value).OriginalValue = previous;
            else
                db.Add(row);
        }

        try
        {
            Stage(LastReceipt.Name, JsonSerializer.Serialize(receipt));
            // An ordinary command must keep the marker for a grant interrupted before ledger completion.
            if (orderHash != null)
                Stage(LastPurchase, orderHash);
            foreach (var change in changes)
                Stage(change.Key.Name, JsonSerializer.Serialize(change.Value));
            await db.SaveChangesAsync();
            CommittedValues = changes.ToDictionary(change => change.Key.Name, change => change.Value);
            return true;
        }
        catch (DbUpdateConcurrencyException error) when (error.Entries.Any(entry => entry.Entity is LocalProgress))
        {
            return false;
        }
        // Concurrent first writes hit the composite primary key before an update can check its token.
        catch (DbUpdateException error) when (error.InnerException is SqliteException { SqliteExtendedErrorCode: 1555 } &&
            error.Entries.Any(entry => entry.Entity is LocalProgress && entry.State == EntityState.Added))
        {
            return false;
        }
        finally
        {
            db.ChangeTracker.Clear();
            _snapshot = null;
        }
    }
}
