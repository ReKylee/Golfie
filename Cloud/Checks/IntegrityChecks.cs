#nullable enable
using System;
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
        var google = new Google();
        using var client = new HttpClient(google);
        var verifier = new PlayIntegrityVerifier(client, Package, new byte[32], new long[] { 12 });
        var request = new EconomyRequest(Guid.NewGuid(), 0, 1, EconomyAction.DailyGift);
        var attempt = new AttemptState(Guid.NewGuid(), 101, 1, 0);

        async Task Check(bool expected, Action<JsonNode>? change = null)
        {
            string hash = request.Hash(Player);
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
            if (await verifier.VerifyAsync(Player, request, hash, attempt, "token") != expected)
                throw new InvalidOperationException($"Unexpected integrity verdict for {request.Action}: {payload}");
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

        request = new EconomyRequest(Guid.NewGuid(), 1, 1, EconomyAction.Win, attempt.Id,
            evidenceHash: new string('A', 43));
        await Check(false);
        verifier = new PlayIntegrityVerifier(client, Package, new byte[32], new long[] { 12 }, new Gameplay());
        await Check(true);
        request = new EconomyRequest(request.RequestId, 1, 1, EconomyAction.Win, attempt.Id,
            evidenceHash: new string('B', 43));
        await Check(false);
    }

    private sealed class Gameplay : IGameplayVerifier
    {
        public ValueTask<byte[]?> VerifyAsync(string playerId, EconomyRequest request, AttemptState attempt) =>
            new(playerId == Player && attempt.Id == request.AttemptId ? new byte[32] : null);
    }

    private sealed class Google : HttpMessageHandler
    {
        public string Response = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string body = await request.Content!.ReadAsStringAsync(token);
            if (request.Method != HttpMethod.Post ||
                request.RequestUri?.AbsoluteUri != $"https://playintegrity.googleapis.com/v1/{Package}:decodeIntegrityToken" ||
                JsonNode.Parse(body)?["integrityToken"]?.GetValue<string>() != "token")
                throw new InvalidOperationException("Unexpected Play Integrity request.");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Response) };
        }
    }
}
