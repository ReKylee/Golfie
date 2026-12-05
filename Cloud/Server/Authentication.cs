using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Golfie.Server;

internal static class Authentication
{
    public static void AddUnityAuthentication(this IServiceCollection services, string projectId, string environmentId)
    {
        services.AddHttpClient(nameof(UnityPlayerTokens), http =>
        {
            http.Timeout = TimeSpan.FromSeconds(10);
            http.MaxResponseContentBufferSize = 128 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddSingleton(provider => new UnityPlayerTokens(provider.GetRequiredService<IHttpClientFactory>(),
            projectId, environmentId, TimeProvider.System));
        services.AddAuthentication("Bearer").AddScheme<AuthenticationSchemeOptions, UnityBearerHandler>("Bearer", null);
    }
}

internal sealed class UnityBearerHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, UnityPlayerTokens tokens)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var authorization = Request.Headers.Authorization;
        if (authorization.Count != 1 || !AuthenticationHeaderValue.TryParse(authorization[0], out var header) ||
            !header.Scheme.Equals(Scheme.Name, StringComparison.OrdinalIgnoreCase) || header.Parameter is null)
            return AuthenticateResult.NoResult();

        string? player = await tokens.ValidateAsync(header.Parameter, Context.RequestAborted);
        if (player is null)
            return AuthenticateResult.Fail("Invalid player token.");

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, player)],
            Scheme.Name, ClaimTypes.NameIdentifier, ClaimTypes.Role);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = Scheme.Name;
        return base.HandleChallengeAsync(properties);
    }
}

internal sealed class UnityPlayerTokens(IHttpClientFactory clients, string projectId, string environmentId, TimeProvider clock)
{
    internal const string Issuer = "https://player-auth.services.api.unity.com";

    private readonly JsonWebTokenHandler _handler = new() { MaximumTokenSizeInBytes = 8192 };
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private volatile KeySet? _cached;
    private DateTimeOffset _nextRefresh;

    private sealed record KeySet(TokenValidationParameters Validation, DateTimeOffset Expires);

    public async Task<string?> ValidateAsync(string token, CancellationToken cancellationToken)
    {
        if (!_handler.CanReadToken(token))
            return null;

        var keys = _cached;
        if (keys is null || keys.Expires <= clock.GetUtcNow())
            keys = await RefreshAsync(cancellationToken);

        var result = await _handler.ValidateTokenAsync(token, keys.Validation);
        if (!result.IsValid && result.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            var updated = await RefreshAsync(cancellationToken);
            if (updated != keys)
                result = await _handler.ValidateTokenAsync(token, updated.Validation);
        }

        if (!result.IsValid || result.SecurityToken is not JsonWebToken jwt ||
            string.IsNullOrEmpty(jwt.Kid) ||
            !jwt.TryGetPayloadValue<string>("project_id", out var project) || project != projectId ||
            jwt.Audiences.Any(a => a.StartsWith("svc:", StringComparison.Ordinal)) ||
            jwt.Audiences.Count(a => a.StartsWith("envId:", StringComparison.Ordinal)) != 1)
            return null;

        string player = jwt.Subject;
        return player is { Length: > 0 and <= 255 } &&
            player.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? player : null;
    }

    private async Task<KeySet> RefreshAsync(CancellationToken cancellationToken)
    {
        await _refresh.WaitAsync(cancellationToken);
        try
        {
            var now = clock.GetUtcNow();
            // An arbitrary kid must never cause one Unity call per unauthenticated request.
            if (now < _nextRefresh)
                return _cached is { } keys && keys.Expires > now ? keys :
                    throw new HttpRequestException("Player signing keys unavailable.");

            _nextRefresh = now.AddMinutes(1);
            using var http = clients.CreateClient(nameof(UnityPlayerTokens));
            // The bounded refresh is shared even if the request that initiated it disconnects.
            string json = await http.GetStringAsync(Issuer + "/.well-known/jwks.json");
            IList<SecurityKey> signingKeys;
            try
            {
                signingKeys = new JsonWebKeySet(json).GetSigningKeys();
            }
            catch (ArgumentException)
            {
                throw new HttpRequestException("Invalid player signing keys.");
            }
            if (signingKeys.Count == 0)
                throw new HttpRequestException("No player signing keys.");

            var validation = new TokenValidationParameters
            {
                ValidIssuer = Issuer,
                ValidAudience = "envId:" + environmentId,
                IgnoreTrailingSlashWhenValidatingAudience = false,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                IssuerSigningKeys = signingKeys,
                ValidateIssuerSigningKey = true,
                TryAllIssuerSigningKeys = false,
                ClockSkew = TimeSpan.FromSeconds(15)
            };
            return _cached = new KeySet(validation, now.AddHours(8));
        }
        finally
        {
            _refresh.Release();
        }
    }
}
