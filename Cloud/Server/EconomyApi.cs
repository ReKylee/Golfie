using System.Data.Common;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Golfie.Backend;
using Golfie.Economy;
using Golfie.Save;
using Microsoft.EntityFrameworkCore;

namespace Golfie.Server;

internal static class EconomyApi
{
    private sealed record OpenAccount(string Proof);
    private sealed record Command(EconomyRequest Request, string Proof);
    private sealed record Order(string CatalogListingId, [property: JsonPropertyName("uSKU")] string USku, string Evidence, string Proof);

    public static void AddEconomyApi(this IServiceCollection services, ReleaseProvider releases)
    {
        services.AddSingleton(releases);
        services.AddScoped<PlayerSession>();
        services.AddAuthorization();
        services.ConfigureHttpJsonOptions(json =>
        {
            var options = json.SerializerOptions;
            options.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            options.AllowDuplicateProperties = false;
            options.PropertyNameCaseInsensitive = false;
            options.RespectRequiredConstructorParameters = true;
            options.NumberHandling = JsonNumberHandling.Strict;
            options.MaxDepth = 16;
        });
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, int>(_ =>
                    RateLimitPartition.GetConcurrencyLimiter(0, _ => new() { PermitLimit = 64 })),
                PartitionedRateLimiter.Create<HttpContext, int>(_ =>
                    RateLimitPartition.GetTokenBucketLimiter(0, _ => new()
                    {
                        TokenLimit = 100, TokensPerPeriod = 20, ReplenishmentPeriod = TimeSpan.FromSeconds(1)
                    })));
            options.AddPolicy("player", (HttpContext context) =>
                RateLimitPartition.GetTokenBucketLimiter(context.User.Identity!.Name!, _ => new()
                {
                    TokenLimit = 12, TokensPerPeriod = 1, ReplenishmentPeriod = TimeSpan.FromSeconds(1)
                }));
        });
    }

    public static void MapEconomyApi(this WebApplication app, bool checkout)
    {
        app.Use(HandleFailures);
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapGet("/health", () => Results.NoContent()).DisableRateLimiting();

        var api = app.MapGroup("/v1").RequireAuthorization().RequireRateLimiting("player");
        api.MapGet("/rules", async (ReleaseProvider releases, PurchaseDbContext db, CancellationToken ct) =>
        {
            var (economy, courses) = (await releases.GetAsync(db, ct)).CurrentJson;
            return Results.Text($$"""{"economy":{{economy}},"courses":{{courses}}}""", "application/json");
        });
        api.MapPost("/account", async (OpenAccount open, PlayerSession player, IEconomyVerifier integrity, CancellationToken ct) =>
            await player.OpenAsync(open.Proof, integrity, ct) is { } account
                ? Results.Ok(account)
                : Results.UnprocessableEntity(new { error = "app_unverified" }));
        api.MapGet("/progress", async (PlayerSession player, CancellationToken ct) =>
            await player.ReadAsync(ct) is { } account ? Results.Ok(account) : Results.NotFound());

        api.MapPost("/commands", async (Command command, PlayerSession player, IEconomyVerifier integrity, CancellationToken ct) =>
        {
            var request = command.Request;
            if (!request.Valid || !Proof.Valid(command.Proof))
                return Results.BadRequest();
            return Results.Ok(await player.ExecuteAsync(request, command.Proof, integrity, ct));
        });
        api.MapGet("/iap/{catalogListingId}", async (string catalogListingId, [Microsoft.AspNetCore.Mvc.FromQuery(Name = "uSKU")] string uSku, PlayerSession player, CancellationToken ct) =>
        {
            if (!Shop.IsListingId(catalogListingId) || !Item.IsUSku(uSku)) return Results.BadRequest();
            bool available = checkout && await player.PreflightAsync(catalogListingId, uSku, ct);
            return Results.Ok(new { available, catalogListingId, uSKU = uSku, accountId = GooglePlayPurchases.ObfuscatedAccountId(player.PlayerId) });
        });
        // Closing checkout must not strand an order that was already paid.
        api.MapPost("/iap/redeem", Redeem);
    }

    private static async Task<IResult> Redeem(Order order, PlayerSession player,
        IEconomyVerifier integrity, IPurchaseVerifier billing, CancellationToken cancellation)
    {
        if (!Proof.Valid(order.Proof) || !Proof.Valid(order.Evidence) ||
            !Shop.IsListingId(order.CatalogListingId) || !Item.IsUSku(order.USku))
            return Results.BadRequest();
        var (outcome, grant) = await player.RedeemAsync(order.CatalogListingId, order.USku, order.Evidence, order.Proof,
            integrity, billing, cancellation);
        return outcome switch
        {
            Redemption.Granted => Results.Ok(new { order.CatalogListingId, uSKU = order.USku, outcome = "granted", grant!.Receipt, grant.Values }),
            Redemption.AlreadyGranted => Results.Ok(new { order.CatalogListingId, uSKU = order.USku, outcome = "already_granted" }),
            Redemption.Blocked => Results.Conflict(new { error = "fulfillment_blocked" }),
            Redemption.Retry => Results.Conflict(new { error = "retry_order" }),
            _ => Results.UnprocessableEntity(new { error = "order_unverified" })
        };
    }

    private static async Task HandleFailures(HttpContext context, RequestDelegate next)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            await next(context);
        }
        catch (Exception error) when (!context.Response.HasStarted)
        {
            if (context.RequestAborted.IsCancellationRequested) return;
            int status = error switch
            {
                BadHttpRequestException bad => bad.StatusCode,
                AccountNotOpenException => StatusCodes.Status409Conflict,
                HttpRequestException or OperationCanceledException or DbException or DbUpdateException or IOException
                    => StatusCodes.Status503ServiceUnavailable,
                _ => StatusCodes.Status500InternalServerError
            };
            // Provider errors can include a purchase token in a URL. Never log messages, bodies or headers.
            if (status >= 500)
                context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Golfie.Api")
                    .LogError("Request {TraceId} failed ({Failure})", context.TraceIdentifier, error.GetType().Name);
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(new
            {
                error = error is AccountNotOpenException ? "open_account" : "request_failed",
                traceId = context.TraceIdentifier
            });
        }
    }
}
