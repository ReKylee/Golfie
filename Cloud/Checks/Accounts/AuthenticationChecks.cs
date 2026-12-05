using System;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

internal static class AuthenticationChecks
{
    public static string UseTestIdentity(IServiceCollection services, string project, string environment, string player)
    {
        using var key = RSA.Create(2048);
        var keys = new SigningKeys(key);
        services.AddHttpClient(nameof(UnityPlayerTokens)).ConfigurePrimaryHttpMessageHandler(() => keys);
        return Sign(key, "first", project, environment, player);
    }

    private static string Sign(RSA key, string id, string project = "project", string env = "live",
        string player = "abc", string issuer = UnityPlayerTokens.Issuer,
        int offset = 0, string audience = "envName:production", string algorithm = "RS256")
    {
        long start = DateTimeOffset.UtcNow.AddHours(offset).ToUnixTimeSeconds();
        var payload = JsonSerializer.Serialize(new
        {
            iss = issuer, sub = player, project_id = project,
            aud = new[] { "envId:" + env, audience }, nbf = start, exp = start + 3600
        });
        return new JsonWebTokenHandler().CreateToken(payload,
            new SigningCredentials(new RsaSecurityKey(key) { KeyId = id }, algorithm));
    }

    public static async Task RunAsync()
    {
        using var first = RSA.Create(2048);
        using var second = RSA.Create(2048);
        using var keys = new SigningKeys(first);
        var clock = new Clock();
        var validator = new UnityPlayerTokens(keys, "project", "live", clock);

        async Task Check(string token, bool accepted)
        {
            if (await validator.ValidateAsync(token, default) != (accepted ? "abc" : null))
                throw new InvalidOperationException("Unexpected player authentication result.");
        }

        string valid = Sign(first, "first");
        string rotated = Sign(second, "second");
        await Task.WhenAll(Check(valid, true), Check(valid, true));
        await Check("a.b.c", false);
        await Check(Sign(first, "first", project: "other"), false);
        await Check(Sign(first, "first", env: "test"), false);
        await Check(Sign(first, "first", player: "../abc"), false);
        await Check(Sign(first, "first", issuer: "other"), false);
        await Check(Sign(first, "first", offset: -2), false);
        await Check(Sign(first, "first", offset: 1), false);
        await Check(Sign(first, "first", audience: "svc:leaderboards"), false);
        await Check(Sign(first, "first", audience: "envId:test"), false);
        await Check(Sign(first, "first", algorithm: "RS512"), false);
        await Check(Sign(second, "first"), false);
        await Check(rotated, false);
        if (keys.Fetches != 1)
            throw new InvalidOperationException("Untrusted input bypassed the JWKS refresh limit.");

        clock.Now += TimeSpan.FromMinutes(1);
        keys.Publish(second, "second");
        await Check(rotated, true);
        await Check(valid, false);

        clock.Now += TimeSpan.FromHours(8);
        keys.Publish(first, "first");
        await Check(rotated, false);
        if (keys.Fetches != 3)
            throw new InvalidOperationException("Player signing keys did not rotate and expire.");

        clock.Now += TimeSpan.FromHours(8);
        keys.Unavailable = true;
        for (int i = 0; i < 2; i++)
        {
            try
            {
                await validator.ValidateAsync(valid, default);
                throw new InvalidOperationException("Expired key cache masked a provider outage.");
            }
            catch (HttpRequestException) { }
        }
        if (keys.Fetches != 4)
            throw new InvalidOperationException("Provider failure bypassed the JWKS refresh limit.");
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class SigningKeys : HttpMessageHandler, IHttpClientFactory
    {
        private string _json;
        public int Fetches;
        public bool Unavailable;

        public SigningKeys(RSA first) => Publish(first, "first");

        public void Publish(RSA key, string id)
        {
            var parameters = key.ExportParameters(false);
            var jwk = new { kty = "RSA", kid = id, alg = "RS256", use = "sig",
                e = Base64UrlEncoder.Encode(parameters.Exponent), n = Base64UrlEncoder.Encode(parameters.Modulus) };
            _json = JsonSerializer.Serialize(new { keys = new[] { jwk } });
        }

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri.AbsoluteUri != UnityPlayerTokens.Issuer + "/.well-known/jwks.json")
                throw new InvalidOperationException("Unexpected player key source.");
            Interlocked.Increment(ref Fetches);
            await Task.Yield();
            if (Unavailable)
                return new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable);
            return new HttpResponseMessage { Content = new StringContent(_json) };
        }
    }
}
