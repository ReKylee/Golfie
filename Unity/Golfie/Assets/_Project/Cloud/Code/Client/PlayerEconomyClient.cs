using Unity.Services.CloudCode;

namespace Golfie.Cloud.Client
{
    /// <summary>
    /// Unity generates the player-scoped methods from PlayerEconomy at compile time.
    /// </summary>
    [CloudModuleClient(typeof(global::Golfie.Cloud.PlayerEconomy))]
    public partial class PlayerEconomyClient
    {
    }
}
