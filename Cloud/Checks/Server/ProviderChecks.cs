#nullable enable
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Server;

internal static class ProviderChecks
{
    private const string Account = "golfie-play@example-project.iam.gserviceaccount.com";

    public static async Task RunAsync()
    {
        var server = new Providers();
        using var clients = new ProviderClients(Account, () => server);
        using var cloud = clients.CreateCloudSave("project", "env", "id", "secret");
        try
        {
            await cloud.GetAsync("https://androidpublisher.googleapis.com/");
            throw new Exception("Cloud Save client accepted a foreign destination.");
        }
        catch (InvalidOperationException) when (server.Requests == 0) { }

        var reads = Enumerable.Range(0, 16)
            .Select(_ => cloud.GetStringAsync("https://cloud-save.services.api.unity.com/"))
            .ToArray();
        server.Ready.SetResult();
        await Task.WhenAll(reads);
        if (server.Requests != 17)
            throw new Exception("Concurrent requests must share a single Unity token exchange.");

        await clients.AndroidPublisher.GetStringAsync("https://androidpublisher.googleapis.com/");
        using var rejected = await clients.PlayIntegrity.PostAsync("https://playintegrity.googleapis.com/", null);
        if (rejected.StatusCode != HttpStatusCode.Unauthorized || server.Requests != 22)
            throw new Exception("Both IAM exchanges must share one runtime token and never replay the proof.");

        var expired = new Providers { Expires = DateTimeOffset.UtcNow.AddMinutes(-1) };
        using var other = new ProviderClients(Account, () => expired);
        try
        {
            await other.AndroidPublisher.GetStringAsync("https://androidpublisher.googleapis.com/");
            throw new Exception("Expired IAM token accepted.");
        }
        catch (HttpRequestException) when (expired.Requests == 2) { }
    }

    private sealed class Providers : HttpMessageHandler
    {
        public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public DateTimeOffset Expires { get; init; } = DateTimeOffset.UtcNow.AddHours(1);
        public int Requests;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Requests);
            var uri = request.RequestUri!;
            string? auth = request.Headers.Authorization?.ToString();
            if (uri.AbsoluteUri == "https://services.api.unity.com/auth/v2/token-exchange?projectId=project&environmentId=env"
                && auth == "Basic aWQ6c2VjcmV0" && request.Method == HttpMethod.Post)
            {
                await Ready.Task.WaitAsync(ct);
                return new(HttpStatusCode.Created) { Content = JsonContent.Create(new { accessToken = "unity" }) };
            }
            if (uri.AbsoluteUri == "http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/token"
                && auth == null && request.Headers.GetValues("Metadata-Flavor").Single() == "Google")
                return new(HttpStatusCode.OK)
                {
                    Headers = { { "Metadata-Flavor", "Google" } },
                    Content = JsonContent.Create(new { access_token = "worker", token_type = "Bearer", expires_in = 3600 })
                };
            if (uri.AbsoluteUri == $"https://iamcredentials.googleapis.com/v1/projects/-/serviceAccounts/{Account}:generateAccessToken"
                && request.Method == HttpMethod.Post && auth == "Bearer worker")
            {
                var data = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
                string scope = data.GetProperty("scope").EnumerateArray().Single().GetString()!;
                if (!scope.StartsWith("https://www.googleapis.com/auth/", StringComparison.Ordinal))
                    throw new Exception("Invalid IAM scope.");
                return new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { accessToken = scope.Split('/').Last(), expireTime = Expires })
                };
            }

            return (uri.Host, auth) switch
            {
                ("cloud-save.services.api.unity.com", "Bearer unity") => new(HttpStatusCode.OK),
                ("androidpublisher.googleapis.com", "Bearer androidpublisher") => new(HttpStatusCode.OK),
                ("playintegrity.googleapis.com", "Bearer playintegrity") => new(HttpStatusCode.Unauthorized),
                _ => throw new Exception("Provider credential escaped its intended scope.")
            };
        }
    }
}
