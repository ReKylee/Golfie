using System.Security.Cryptography;
using System.Text.Json;

namespace Golfie.Economy;

// Server-side verification of a single one-time purchase. No verifier grants inventory.
public interface IPurchaseVerifier
{
    Task<VerifiedPurchase?> VerifyAsync(string playerId, string uSku, string evidence,
        CancellationToken cancellationToken = default);
    Task AcknowledgeAsync(VerifiedPurchase order, string evidence);
}

public sealed record VerifiedPurchase
{
    public string Provider { get; }
    public string PurchaseKey { get; }
    public string PlayerId { get; }
    public string USku { get; }
    public bool AlreadyAcknowledged { get; init; }

    // Persisted identity encoding. Changing this would allow a previously paid order to grant again.
    internal string LedgerKey => KeyFor(Provider, PurchaseKey);

    internal static string KeyFor(string provider, string purchaseKey) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new[] { provider, purchaseKey })));

    // Use (Provider, PurchaseKey) for deduplication across accounts and delivery channels.
    public VerifiedPurchase(string provider, string purchaseKey, string playerId, string uSku)
    {
        Provider = provider;
        PurchaseKey = purchaseKey;
        PlayerId = playerId;
        USku = uSku;
    }
}
