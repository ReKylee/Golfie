using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace Golfie.Economy;

public sealed record VoidedOrder(string OrderHash, [property: JsonPropertyName("catalogListingId")] string CatalogListingId,
    [property: JsonPropertyName("uSKU")] string USku,
    [property: JsonConverter(typeof(JsonStringEnumConverter<PurchaseState>))] PurchaseState Status,
    DateTimeOffset VoidedAtUtc);

public static class VoidedOrders
{
    public static async Task<IReadOnlyList<VoidedOrder>> ReadAsync(GooglePlayPurchases billing,
        PurchaseDbContext db, CancellationToken cancellationToken = default)
    {
        var times = await billing.ReadVoidsAsync(cancellationToken);
        var matches = new List<VoidedOrder>();
        foreach (var hashes in times.Keys.Chunk(256))
        {
            var orders = await db.Set<PurchaseDbContext.Order>()
                .Where(order => hashes.Contains(order.Hash))
                .Select(order => new { order.Hash, order.CatalogListingId, order.USku, order.Fulfilled })
                .ToListAsync(cancellationToken);
            foreach (var order in orders)
                matches.Add(new VoidedOrder(order.Hash, order.CatalogListingId, order.USku,
                    order.Fulfilled ? PurchaseState.Fulfilled : PurchaseState.Reserved, times[order.Hash]));
        }
        matches.Sort((a, b) => b.VoidedAtUtc.CompareTo(a.VoidedAtUtc));
        return matches;
    }
}
