#nullable enable
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Economy;

internal static class IntegrityChecks
{
    private const string Player = "project/environment/player";
    private const string Package = "com.TheClub.Golfie";

    public static async Task RunAsync()
    {
        CheckVersionRotation();
        var google = new Google();
        using var client = new HttpClient(google);
        var verifier = new PlayIntegrityVerifier(client, Package, new byte[32], new long[] { 12 });
        var request = new EconomyRequest(Guid.NewGuid(), 0, 1, EconomyAction.DailyGift);

        void SetVerdict(string hash, Action<JsonNode>? change = null)
        {
            JsonNode payload = JsonNode.Parse($$"""
                {
                    "requestDetails": {
                        "requestPackageName": "{{Package}}", "requestHash": "{{hash}}",
                        "timestampMillis": "{{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}}"
                    },
                    "appIntegrity": {
                        "packageName": "{{Package}}", "appRecognitionVerdict": "PLAY_RECOGNIZED",
                        "certificateSha256Digest": ["{{new string('A', 43)}}"], "versionCode": "12"
                    },
                    "accountDetails": { "appLicensingVerdict": "LICENSED" },
                    "deviceIntegrity": { "deviceRecognitionVerdict": ["MEETS_DEVICE_INTEGRITY"] }
                }
                """)!;
            change?.Invoke(payload);
            google.Response = new JsonObject { ["tokenPayloadExternal"] = payload }.ToJsonString();
        }

        async Task Check(bool expected, Action<JsonNode>? change = null)
        {
            string hash = request.Hash(Player);
            SetVerdict(hash, change);
            if (await verifier.VerifyAsync(hash, "token") != expected)
                throw new InvalidOperationException($"Unexpected integrity verdict for {request.Action}: {google.Response}");
        }

        await Check(true);
        await Check(false, p => p["requestDetails"]!["requestHash"] = request.Hash("another-player"));
        await Check(false, p => p["requestDetails"]!["timestampMillis"] = "1");
        await Check(false, p => p["requestDetails"]!["timestampMillis"] = long.MaxValue);
        await Check(false, p => p["appIntegrity"]!["appRecognitionVerdict"] = "UNRECOGNIZED_VERSION");
        await Check(false, p => p["appIntegrity"]!["certificateSha256Digest"]![0] = "unknown");
        await Check(false, p => p["appIntegrity"]!["packageName"] = "another.package");
        await Check(false, p => p["appIntegrity"]!["versionCode"] = "11");
        await Check(false, p => p["accountDetails"]!["appLicensingVerdict"] = "UNLICENSED");
        await Check(false, p => p["deviceIntegrity"] = null);
        await Check(false, p => p["testingDetails"] = new JsonObject { ["isTestingResponse"] = true });

        const string sku = BillingChecks.PackSku;
        const string evidence = """{"purchaseToken":"abc"}""";
        string purchase = ProofHash.Purchase(Player, "mixed_pack", sku, evidence);
        SetVerdict(purchase);
        if (!await verifier.VerifyAsync(purchase, "token") ||
            await verifier.VerifyAsync(purchase, "invalid") ||
            await verifier.VerifyAsync(ProofHash.Purchase(Player, "mixed_pack", sku, evidence + " "), "token") ||
            await verifier.VerifyAsync(ProofHash.Purchase(Player, "mixed_pack_sale", sku, evidence), "token") ||
            await verifier.VerifyAsync(ProofHash.Purchase(Player, "mixed_pack", "com.theclub.golfie.other", evidence), "token") ||
            await verifier.VerifyAsync(ProofHash.Purchase("project/other/player", "mixed_pack", sku, evidence), "token"))
            throw new InvalidOperationException("Purchase proof must match the account, listing, uSKU and exact evidence.");

        SetVerdict(purchase, p => p["requestDetails"]!["timestampMillis"] = "1");
        if (await verifier.VerifyAsync(purchase, "token"))
            throw new InvalidOperationException("Stale purchase proof accepted.");
    }

    private static void CheckVersionRotation()
    {
        string file = Path.GetTempFileName();
        try
        {
            var versions = new Golfie.Server.PlayVersions(file);
            File.WriteAllText(file, "12");
            if (versions.Read(0) is not [12]) throw new InvalidOperationException("Ignored mounted approvals.");
            File.WriteAllText(file, "13,14");
            if (versions.Read(60_000) is not [13, 14]) throw new InvalidOperationException("Stale Play approvals.");
            File.WriteAllText(file, "13,0");
            try { versions.Read(120_000); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Accepted invalid Play approvals.");
        }
        finally { File.Delete(file); }
    }

    private sealed class Google : HttpMessageHandler
    {
        public string Response = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string body = await request.Content!.ReadAsStringAsync(token);
            if (request.Method != HttpMethod.Post ||
                request.RequestUri?.AbsoluteUri != $"https://playintegrity.googleapis.com/v1/{Package}:decodeIntegrityToken")
                throw new InvalidOperationException("Unexpected Play Integrity request.");
            if (JsonNode.Parse(body)?["integrityToken"]?.GetValue<string>() != "token")
                return new HttpResponseMessage(HttpStatusCode.BadRequest);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Response) };
        }
    }
}
