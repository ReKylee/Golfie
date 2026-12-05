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
    internal const string PackSku = "com.theclub.golfie.mixed.pack";
    private const string Package = "com.TheClub.Golfie";

    public static async Task<VerifiedPurchase> RunAsync()
    {
        var google = new Google();
        using var http = new HttpClient(google);
        IPurchaseVerifier billing = new GooglePlayPurchases(http, Package);
        string paid = $$"""
            {
                "purchaseStateContext": {"purchaseState": "PURCHASED"},
                "acknowledgementState": "ACKNOWLEDGEMENT_STATE_PENDING",
                "obfuscatedExternalAccountId": "{{GooglePlayPurchases.ObfuscatedAccountId(Player)}}",
                "productLineItem": [{"productId": "{{PackSku}}", "productOfferDetails": {
                    "quantity": 1, "refundableQuantity": 1,
                    "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"
                } }]
            }
            """;
        static string Payload(string json) =>
            new JsonObject { ["json"] = json, ["signature"] = "sample" }.ToJsonString();
        string evidence = Payload("""{"purchaseToken":"sample+token","purchaseState":0}""");
        Task<VerifiedPurchase?> Verify(string player = Player) =>
            billing.VerifyAsync(player, PackSku, evidence);

        google.Response = paid;
        foreach (string invalid in new[] { "sample+token", "{}", Payload("{"), Payload("{}"),
            Payload("""{"purchaseToken":"../token"}"""), Payload("""{"purchaseToken":"%73ample+token"}"""),
            Payload("""{"purchaseToken":"other","purchaseToken":"sample+token"}""") })
            if (await billing.VerifyAsync(Player, PackSku, invalid) != null)
                throw new InvalidOperationException("Accepted malformed Unity IAP payload.");

        var proof = await Verify();
        if (proof is not { Provider: "GooglePlay", PlayerId: Player, USku: PackSku, PurchaseKey.Length: 64, AlreadyAcknowledged: false } ||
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
        await Reject(p => p["productLineItem"]![0]!["productId"] = "com.theclub.golfie.other");
        await Reject(p => p["productLineItem"]!.AsArray().Add(p["productLineItem"]![0]!.DeepClone()));
        await Reject(p => Offer(p)["quantity"] = 2);
        await Reject(p => Offer(p)["refundableQuantity"] = 0);
        await Reject(p => Offer(p)["consumptionState"] = "CONSUMPTION_STATE_CONSUMED");
        await Reject(p => p["acknowledgementState"] = null);
        await billing.AcknowledgeAsync(proof, evidence);
        google.Response = paid.Replace("ACKNOWLEDGEMENT_STATE_PENDING", "ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED");
        var settled = proof with { AlreadyAcknowledged = true };
        if (await Verify() != settled)
            throw new InvalidOperationException("An acknowledged purchase must be restricted to redelivery.");
        google.Response = google.Response.Replace("CONSUMPTION_STATE_YET_TO_BE_CONSUMED", "CONSUMPTION_STATE_CONSUMED");
        if (await Verify() != settled)
            throw new InvalidOperationException("A consumed purchase must be restricted to redelivery.");
        google.Response = paid.Replace("\"PURCHASED\"", "\"PENDING\",\"purchaseState\":\"PURCHASED\"");
        if (await Verify() != null)
            throw new InvalidOperationException("Accepted contradictory billing evidence.");
        google.Response = paid;
        google.Status = HttpStatusCode.ServiceUnavailable;
        try
        {
            await Verify();
            throw new InvalidOperationException("Provider outage must remain retryable.");
        }
        catch (HttpRequestException error) when (error.StatusCode == google.Status) { }
        return proof;
    }

    private sealed class Google : HttpMessageHandler
    {
        public string Response = "";
        public HttpStatusCode Status = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Method == HttpMethod.Post && request.RequestUri?.AbsoluteUri ==
                $"https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{Package}/purchases/products/{PackSku}/tokens/sample%2Btoken:acknowledge")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
            if (request.Method != HttpMethod.Get || request.RequestUri?.AbsoluteUri !=
                $"https://androidpublisher.googleapis.com/androidpublisher/v3/applications/{Package}/purchases/productsv2/tokens/sample%2Btoken")
                throw new InvalidOperationException("Unexpected Android Publisher request.");
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Response) });
        }
    }
}
