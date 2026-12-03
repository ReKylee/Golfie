#nullable enable
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Golfie.Economy;

public sealed class GooglePlayPurchases : IPurchaseVerifier
{
    private readonly HttpClient _google;
    private readonly string _endpoint;

    // Supply a server-authenticated Android Publisher client. Disable redirects and URL logging:
    // Google requires the purchase token in the request path.
    public GooglePlayPurchases(HttpClient google, string package)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(package);
        _google = google ?? throw new ArgumentNullException(nameof(google));
        _endpoint = "https://androidpublisher.googleapis.com/androidpublisher/v3/applications/"
            + Uri.EscapeDataString(package) + "/purchases/productsv2/tokens/";
    }

    // Use this value at checkout. Recompute it from the authenticated, scoped player on the server.
    public static string ObfuscatedAccountId(string playerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playerId);
        return Fingerprint(playerId);
    }

    // Product ID must come from the server's consumable catalog. A positive result still requires
    // a durable, globally unique token reservation and idempotent fulfillment before confirmation.
    public async Task<VerifiedPurchase?> VerifyAsync(string playerId, string storeProductId,
        string evidence, CancellationToken cancellationToken = default)
    {
        string? purchaseToken = ReadToken(evidence);
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(storeProductId) ||
            string.IsNullOrWhiteSpace(purchaseToken) || purchaseToken.Length > 4096 ||
            purchaseToken is "." or ".." || purchaseToken != purchaseToken.Trim())
            return null;

        using var response = await _google.GetAsync(_endpoint + Uri.EscapeDataString(purchaseToken), cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
            return null;

        Purchase? purchase;
        try
        {
            purchase = await response.Content.ReadFromJsonAsync<Purchase>(cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }

        if (purchase?.PurchaseStateContext?.PurchaseState != "PURCHASED" ||
            purchase.TestPurchaseContext != null ||
            purchase.ObfuscatedExternalAccountId != ObfuscatedAccountId(playerId) ||
            purchase.ProductLineItem is not [var item] || item?.ProductId != storeProductId ||
            item.ProductOfferDetails is not
            {
                Quantity: 1, RefundableQuantity: 1, ConsumptionState: "CONSUMPTION_STATE_YET_TO_BE_CONSUMED",
                RentOfferDetails: null, PreorderOfferDetails: null
            })
            return null;

        return new VerifiedPurchase("GooglePlay", Fingerprint(purchaseToken), playerId, storeProductId);
    }

    // Unity IAP's Google Play Payload contains the original purchase JSON as a string.
    // Extract only the lookup token. The Android Publisher response establishes payment.
    private static readonly JsonSerializerOptions PayloadOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        MaxDepth = 16
    };

    private static string? ReadToken(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload) || payload.Length > 65536)
            return null;
        try
        {
            var purchase = JsonSerializer.Deserialize<PlayPayload>(payload, PayloadOptions)?.Json;
            return purchase == null ? null : JsonSerializer.Deserialize<PlayToken>(purchase, PayloadOptions)?.PurchaseToken;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record PlayPayload(string? Json);
    private sealed record PlayToken(string? PurchaseToken);

    private static string Fingerprint(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private sealed record Purchase(State? PurchaseStateContext, string? ObfuscatedExternalAccountId,
        JsonElement? TestPurchaseContext, Item[]? ProductLineItem);
    private sealed record State(string? PurchaseState);
    private sealed record Item(string? ProductId, Offer? ProductOfferDetails);
    private sealed record Offer(int Quantity, int RefundableQuantity, string? ConsumptionState,
        JsonElement? RentOfferDetails, JsonElement? PreorderOfferDetails);
}
