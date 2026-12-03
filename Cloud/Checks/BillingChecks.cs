#nullable enable
using System;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Economy;

internal static class BillingChecks
{
    private const string Player = "project/environment/player";
    private const string Product = "diamond_pack";
    private const string Package = "com.TheClub.Golfie";

    public static async Task RunAsync()
    {
        var google = new Google();
        using var http = new HttpClient(google);
        IPurchaseVerifier billing = new GooglePlayPurchases(http, Package);
        string paid = $$"""
            {
                "purchaseStateContext": {"purchaseState": "PURCHASED"},
                "obfuscatedExternalAccountId": "{{GooglePlayPurchases.ObfuscatedAccountId(Player)}}",
                "productLineItem": [{"productId": "{{Product}}", "productOfferDetails": {
                    "quantity": 1, "refundableQuantity": 1,
                    "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"
                } }]
            }
            """;
        static string Payload(string json) =>
            new JsonObject { ["json"] = json, ["signature"] = "sample" }.ToJsonString();
        string evidence = Payload("""{"purchaseToken":"sample+token","purchaseState":0}""");
        Task<VerifiedPurchase?> Verify(string player = Player) =>
            billing.VerifyAsync(player, Product, evidence);

        google.Response = paid;
        foreach (string invalid in new[] { "sample+token", "{}", Payload("{"), Payload("{}"),
            Payload("""{"purchaseToken":"other","purchaseToken":"sample+token"}""") })
            if (await billing.VerifyAsync(Player, Product, invalid) != null)
                throw new InvalidOperationException("Accepted malformed Unity IAP payload.");

        var proof = await Verify();
        if (proof is not { Provider: "GooglePlay", PlayerId: Player, StoreProductId: Product, PurchaseKey.Length: 64 } ||
            proof != await Verify() || await Verify("another-player") != null)
            throw new InvalidOperationException("Invalid purchase identity or retry fingerprint.");

        async Task Reject(Action<JsonNode> change)
        {
            var purchase = JsonNode.Parse(paid)!;
            change(purchase);
            google.Response = purchase.ToJsonString();
            if (await Verify() != null)
                throw new InvalidOperationException("Accepted an ineligible purchase.");
        }

        static JsonNode Offer(JsonNode p) => p["productLineItem"]![0]!["productOfferDetails"]!;
        await Reject(p => p["purchaseStateContext"]!["purchaseState"] = "PENDING");
        await Reject(p => p["testPurchaseContext"] = new JsonObject());
        await Reject(p => p["obfuscatedExternalAccountId"] = null);
        await Reject(p => p["productLineItem"]![0]!["productId"] = "different_product");
        await Reject(p => p["productLineItem"]!.AsArray().Add(p["productLineItem"]![0]!.DeepClone()));
        await Reject(p => Offer(p)["quantity"] = 2);
        await Reject(p => Offer(p)["refundableQuantity"] = 0);
        await Reject(p => Offer(p)["consumptionState"] = "CONSUMPTION_STATE_CONSUMED");
        google.Response = "{";
        if (await Verify() != null)
            throw new InvalidOperationException("Accepted malformed billing evidence.");
        google.Response = paid;
        google.Status = HttpStatusCode.ServiceUnavailable;
        if (await Verify() != null)
            throw new InvalidOperationException("Accepted an unsuccessful Google response.");
    }

    private sealed class Google : HttpMessageHandler
    {
        public string Response = "";
        public HttpStatusCode Status = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Method != HttpMethod.Get || request.RequestUri?.AbsoluteUri !=
                $"https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{Package}/purchases/productsv2/tokens/sample%2Btoken")
                throw new InvalidOperationException("Unexpected Android Publisher request.");
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Response) });
        }
    }
}
