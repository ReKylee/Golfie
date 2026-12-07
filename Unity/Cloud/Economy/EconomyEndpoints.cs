using Golfie.Contracts;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Model;

namespace Golfie.Cloud;

/// <summary>
/// Unity SDK 2.10 cannot send a player scope, so this entry point adds the authenticated scope server-side.
/// </summary>
public sealed partial class EconomyEndpoints
{
    private readonly IGameApiClient _api;
    public EconomyEndpoints(IGameApiClient api) => _api = api;

    [CloudCodeFunction("OpenSession")]
    public Task<SessionInfo> OpenSession(IExecutionContext context) =>
        Invoke<SessionInfo>(context, "OpenSessionScoped", null);

    [CloudCodeFunction("ExecuteBatch")]
    public Task<BatchResult> ExecuteBatch(IExecutionContext context, ExecuteBatchRequest request) =>
        Invoke<BatchResult>(context, "ExecuteBatchScoped", request);

    [CloudCodeFunction("PreparePurchase")]
    public Task<PurchaseCheckout> PreparePurchase(IExecutionContext context, PreparePurchaseRequest request) =>
        Invoke<PurchaseCheckout>(context, "PreparePurchaseScoped", request);

    [CloudCodeFunction("RedeemPurchase")]
    public Task<PurchaseResult> RedeemPurchase(IExecutionContext context, RedeemPurchaseRequest request) =>
        Invoke<PurchaseResult>(context, "RedeemPurchaseScoped", request);

    private async Task<T> Invoke<T>(IExecutionContext context, string function, object request)
    {
        if (string.IsNullOrEmpty(context.PlayerId) || string.IsNullOrEmpty(context.AccessToken))
            throw new UnauthorizedAccessException("A signed-in Unity player is required.");
        var arguments = new Dictionary<string, object> { ["playerAccessToken"] = context.AccessToken };
        if (request != null) arguments["request"] = request;
        var response = await _api.CloudCode.RunModuleAsync(context, context.ServiceToken, context.ProjectId,
            EconomyLimits.ModuleName, function,
            new RunModuleArguments(arguments, new ModuleScope(ModuleScopeType.Player, context.PlayerId)));
        return ReadResponse<T>(response.Data.Output);
    }
}
