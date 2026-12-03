#nullable enable
using System.Threading;
using System.Threading.Tasks;

namespace Golfie.Economy;

// Server-side verification of a single one-time purchase. No verifier grants inventory.
public interface IPurchaseVerifier
{
    Task<VerifiedPurchase?> VerifyAsync(string playerId, string storeProductId, string evidence,
        CancellationToken cancellationToken = default);
}

public sealed record VerifiedPurchase
{
    public string Provider { get; }
    public string PurchaseKey { get; }
    public string PlayerId { get; }
    public string StoreProductId { get; }

    // Use (Provider, PurchaseKey) for deduplication across accounts and delivery channels.
    internal VerifiedPurchase(string provider, string purchaseKey, string playerId, string storeProductId)
    {
        Provider = provider;
        PurchaseKey = purchaseKey;
        PlayerId = playerId;
        StoreProductId = storeProductId;
    }
}
