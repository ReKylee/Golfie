using Microsoft.Extensions.DependencyInjection;
using Unity.Services.CloudCode.Apis.Extensions;
using Unity.Services.CloudCode.Core;

namespace Golfie.Cloud
{
    public sealed class CloudSetup : ICloudCodeSetup
    {
        public void Setup(ICloudCodeConfig config)
        {
            config.AddGameApiClient();
            config.Dependencies.AddSingleton<RulesResolver>();
            config.Dependencies.AddSingleton<GooglePlayServices>();
        }
    }
}
