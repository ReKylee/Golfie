namespace Golfie.Economy;

public interface IAccountClaims
{
    /// <summary>
    /// Permanently reserve the right to initialize a scoped player's protected receipt.
    /// </summary>
    Task<bool> TryClaimProvisioningAsync(string playerId, CancellationToken cancellationToken = default);
}
