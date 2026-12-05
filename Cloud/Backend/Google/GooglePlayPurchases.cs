#nullable enable
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Golfie.Economy;

public sealed partial class GooglePlayPurchases : IPurchaseVerifier
{
    private const string Provider = "GooglePlay";
    private readonly HttpClient _google;
    private readonly string _endpoint;

    // Supply a server-authenticated Android Publisher client. Disable redirects and URL logging:
    // Google requires the purchase token in the request path.
    public GooglePlayPurchases(HttpClient google, string package)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(package);
        _google = google ?? throw new ArgumentNullException(nameof(google));
        _endpoint = "https://androidpublisher.googleapis.com/androidpublisher/v3/applications/"
            + Uri.EscapeDataString(package) + "/purchases/";
    }

    // Use this value at checkout. Recompute it from the authenticated, scoped player on the server.
    public static string ObfuscatedAccountId(string playerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playerId);
        return ProofHash.Fingerprint(playerId);
    }

    // Product ID must come from the server's approved one-time offers. A positive result still requires
    // a durable, globally unique token reservation and idempotent fulfillment before confirmation.
    public async Task<VerifiedPurchase?> VerifyAsync(string playerId, string uSku,
        string evidence, CancellationToken cancellationToken = default)
    {
        string? purchaseToken = ReadToken(evidence);
        if (string.IsNullOrWhiteSpace(playerId) || !Item.IsUSku(uSku) || purchaseToken == null)
            return null;

        using var response = await _google.GetAsync(
            _endpoint + "productsv2/tokens/" + Uri.EscapeDataString(purchaseToken), cancellationToken);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Gone)
            return null;
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.OK)
            return null;

        Purchase? purchase;
        try
        {
            purchase = await response.Content.ReadFromJsonAsync<Purchase>(PayloadOptions, cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }

        if (purchase?.PurchaseStateContext?.PurchaseState != "PURCHASED" ||
            purchase.TestPurchaseContext != null ||
            purchase.ObfuscatedExternalAccountId != ObfuscatedAccountId(playerId) ||
            purchase.ProductLineItem is not [var item] || item?.ProductId != uSku ||
            item.ProductOfferDetails is not
            {
                Quantity: 1, RefundableQuantity: 1,
                RentOfferDetails: null, PreorderOfferDetails: null
            })
            return null;

        // Consumption implies acknowledgement. Reject missing and contradictory states.
        bool? acknowledged = (purchase.AcknowledgementState, item.ProductOfferDetails.ConsumptionState) switch
        {
            ("ACKNOWLEDGEMENT_STATE_PENDING", "CONSUMPTION_STATE_YET_TO_BE_CONSUMED") => false,
            ("ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED",
                "CONSUMPTION_STATE_YET_TO_BE_CONSUMED" or "CONSUMPTION_STATE_CONSUMED") => true,
            _ => null
        };
        return acknowledged.HasValue
            ? new VerifiedPurchase(Provider, ProofHash.Fingerprint(purchaseToken), playerId, item.ProductId)
                { AlreadyAcknowledged = acknowledged.Value }
            : null;
    }

    public async Task AcknowledgeAsync(VerifiedPurchase order, string evidence)
    {
        string? token = ReadToken(evidence);
        if (token == null || order.Provider != Provider || order.PurchaseKey != ProofHash.Fingerprint(token) ||
            !Item.IsUSku(order.USku) || order.AlreadyAcknowledged)
            throw new InvalidOperationException("Expected matching evidence for a pending order.");

        // Leave consumption to Unity IAP's ConfirmPurchase. Keep tokens out of the ledger.
        using var response = await _google.PostAsJsonAsync(
            $"{_endpoint}products/{order.USku}/tokens/{Uri.EscapeDataString(token)}:acknowledge", new { });
        response.EnsureSuccessStatusCode();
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
        if (!Proof.Valid(payload))
            return null;
        try
        {
            var purchase = JsonSerializer.Deserialize<PlayPayload>(payload, PayloadOptions)?.Json;
            var token = purchase == null ? null : JsonSerializer.Deserialize<PlayToken>(purchase, PayloadOptions)?.PurchaseToken;
            return token is { Length: > 0 and <= 4096 } and not ("." or "..") &&
                !token.Any(c => c is < '!' or > '~' or '/' or '\\' or '%') ? token : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record PlayPayload(string? Json);
    private sealed record PlayToken(string? PurchaseToken);

    private sealed record Purchase(State? PurchaseStateContext, string? AcknowledgementState, string? ObfuscatedExternalAccountId,
        JsonElement? TestPurchaseContext, LineItem[]? ProductLineItem);
    private sealed record State(string? PurchaseState);
    private sealed record LineItem(string? ProductId, Offer? ProductOfferDetails);
    private sealed record Offer(int Quantity, int RefundableQuantity, string? ConsumptionState,
        JsonElement? RentOfferDetails, JsonElement? PreorderOfferDetails);
}
