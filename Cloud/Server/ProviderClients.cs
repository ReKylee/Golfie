using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Golfie.Server;

// Singleton. Keep credentials per destination and attach them to individual requests.
internal sealed class ProviderClients : IDisposable
{
    private readonly HttpClient _exchange;
    private readonly HttpClient _iam;
    private readonly Func<HttpMessageHandler> _transport;

    public HttpClient PlayIntegrity { get; }
    public HttpClient AndroidPublisher { get; }

    public ProviderClients(string playServiceAccount, Func<HttpMessageHandler>? transport = null)
    {
        if (!Regex.IsMatch(playServiceAccount, @"\A[a-z0-9-]+@[a-z0-9-]+\.iam\.gserviceaccount\.com\z"))
            throw new ArgumentException("Expected a dedicated Play service account email.", nameof(playServiceAccount));

        _transport = transport ?? CreateTransport;
        _exchange = Client(_transport());
        _iam = Client(new BearerHandler(_transport(), "iamcredentials.googleapis.com", GetRuntimeCredentialAsync));
        PlayIntegrity = Google("playintegrity");
        AndroidPublisher = Google("androidpublisher");

        HttpClient Google(string scope) => Client(new BearerHandler(_transport(), scope + ".googleapis.com",
            () => ImpersonateAsync(playServiceAccount, scope)));
    }

    public HttpClient CreateCloudSave(string projectId, string environmentId, string unityKeyId, string unitySecret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unityKeyId);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitySecret);
        var basic = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(unityKeyId + ":" + unitySecret)));
        var endpoint = "https://services.api.unity.com/auth/v2/token-exchange?projectId=" +
            Uri.EscapeDataString(projectId) + "&environmentId=" + Uri.EscapeDataString(environmentId);

        return Client(new BearerHandler(_transport(), "cloud-save.services.api.unity.com",
            () => ExchangeUnityAsync(endpoint, basic)));
    }

    private async Task<Credential> ExchangeUnityAsync(string endpoint, AuthenticationHeaderValue basic)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = basic;
        using var response = await _exchange.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadFromJsonAsync<JsonElement>();
        // Unity v2 issues one-hour tokens. Its response has no expires_in field.
        return new Credential(data.GetProperty("accessToken").GetString(), 3600);
    }

    private async Task<Credential> GetRuntimeCredentialAsync()
    {
        // Cloud Run and Compute Engine attach the worker identity through the local metadata server.
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "http://metadata.google.internal/computeMetadata/v1/instance/service-accounts/default/token");
        request.Headers.Add("Metadata-Flavor", "Google");
        using var response = await _exchange.SendAsync(request);
        response.EnsureSuccessStatusCode();
        if (!response.Headers.TryGetValues("Metadata-Flavor", out var values) || !values.Contains("Google"))
            throw new HttpRequestException("Unexpected metadata provider.");
        var data = await response.Content.ReadFromJsonAsync<JsonElement>();
        if (data.GetProperty("token_type").GetString() != "Bearer")
            throw new HttpRequestException("Unexpected credential type.");
        return new Credential(data.GetProperty("access_token").GetString(), data.GetProperty("expires_in").GetInt32());
    }

    private async Task<Credential> ImpersonateAsync(string serviceAccount, string scope)
    {
        using var response = await _iam.PostAsJsonAsync(
            $"https://iamcredentials.googleapis.com/v1/projects/-/serviceAccounts/{serviceAccount}:generateAccessToken",
            new { scope = new[] { "https://www.googleapis.com/auth/" + scope } });
        response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadFromJsonAsync<JsonElement>();
        var remaining = data.GetProperty("expireTime").GetDateTimeOffset() - DateTimeOffset.UtcNow;
        return new Credential(data.GetProperty("accessToken").GetString(), (int)remaining.TotalSeconds);
    }

    // No HTTP factory logging or URI-bearing trace headers. Play puts the purchase token in the path.
    private static SocketsHttpHandler CreateTransport() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        ActivityHeadersPropagator = null,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(5),
        MaxConnectionsPerServer = 64
    };

    private static HttpClient Client(HttpMessageHandler handler) => new(handler)
    {
        Timeout = TimeSpan.FromSeconds(20),
        MaxResponseContentBufferSize = 256 * 1024
    };

    public void Dispose()
    {
        AndroidPublisher.Dispose();
        PlayIntegrity.Dispose();
        _iam.Dispose();
        _exchange.Dispose();
    }

    private sealed class Credential(string? token, int expiresIn)
    {
        public AuthenticationHeaderValue Header { get; } =
            string.IsNullOrWhiteSpace(token) || expiresIn < 30
                ? throw new HttpRequestException("Missing or expiring provider credential.")
                : new("Bearer", token);

        public long RefreshAt { get; } = Environment.TickCount64 +
            (Math.Min(expiresIn, 3600) - Math.Min(expiresIn / 2, 120)) * 1000L;
    }

    private sealed class BearerHandler(HttpMessageHandler transport, string host,
        Func<Task<Credential>> refresh) : DelegatingHandler(transport)
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private Credential? _credential;
        private long _retryAt;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri is not { Scheme: "https", IsDefaultPort: true, UserInfo: "" } uri ||
                uri.Host != host || request.Headers.Host != null)
                throw new InvalidOperationException("Unexpected credential destination.");

            var credential = await GetCredentialAsync(ct);
            request.Headers.Authorization = credential.Header;
            var response = await base.SendAsync(request, ct);
            // Refresh a rejected token on the next call. Never replay a write or a one-use proof.
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                Interlocked.CompareExchange(ref _credential, null, credential);
            return response;
        }

        private async Task<Credential> GetCredentialAsync(CancellationToken ct)
        {
            await _gate.WaitAsync(ct);
            try
            {
                if (_credential is { } current && Environment.TickCount64 < current.RefreshAt)
                    return current;
                if (Environment.TickCount64 < _retryAt)
                    throw new HttpRequestException("Provider credentials unavailable.");
                try
                {
                    // The bounded refresh serves all players. One disconnect cannot abort it.
                    return _credential = await refresh();
                }
                finally
                {
                    // Avoid hammering token endpoints on outages or repeated 401 responses.
                    _retryAt = Environment.TickCount64 + 5000;
                }
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
