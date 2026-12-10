using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Save;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.RemoteConfig.Model;
using SettingType = Unity.Services.RemoteConfig.Model.SettingsDeliveryRequest.TypeEnum;

namespace Golfie.Cloud
{
    /// <summary>Resolves immutable versioned resource manifests and caches their validated indexes.</summary>
    public sealed partial class RulesResolver
    {
        private const int CachedVersions = 16;
        private readonly IGameApiClient _api;
        private readonly Dictionary<string, EconomyRules> _definitions = new(StringComparer.Ordinal);
        private readonly Queue<string> _order = new();
        private readonly object _gate = new();

        public RulesResolver(IGameApiClient api) => _api = api;

        internal async Task<(EconomyRules Rules, Metadata Assignment, bool RequiresIntegrity)> ActiveAsync(
            IExecutionContext context)
        {
            // Key filters match substrings; excluding JSON keeps retained manifests out of every active read.
            var response = await ReadAsync(context,
                new[] { SaveKeys.ConfigKey, SaveKeys.IntegrityConfigKey }, SettingType.Int, SettingType.Bool);
            int version = ReadVersion(Required(response, SaveKeys.ConfigKey));
            var rules = await ResolveAsync(context, version);
            return (rules, response.Metadata, RequiresIntegrity(context.EnvironmentName,
                ReadIntegrity(response.Configs.Settings.GetValueOrDefault(SaveKeys.IntegrityConfigKey))));
        }

        internal Task<EconomyRules> VersionAsync(IExecutionContext context, int version) =>
            ResolveAsync(context, version);

        internal async Task<bool> RequiresIntegrityAsync(IExecutionContext context)
        {
            if (context.EnvironmentName != "development") return true;
            var response = await ReadAsync(context, new[] { SaveKeys.IntegrityConfigKey }, SettingType.Bool);
            return RequiresIntegrity(context.EnvironmentName,
                ReadIntegrity(response.Configs.Settings.GetValueOrDefault(SaveKeys.IntegrityConfigKey)));
        }

        internal static bool RequiresIntegrity(string environmentName, bool? configured) =>
            environmentName != "development" || configured != false;

        private async Task<EconomyRules> ResolveAsync(IExecutionContext context, int version)
        {
            if (version <= 0) throw new InvalidDataException("The active economy version is invalid.");
            string id = context.ProjectId + "/" + context.EnvironmentId + "/" + version;
            lock (_gate) if (_definitions.TryGetValue(id, out var cached)) return cached;
            string key = SaveKeys.ConfigVersion(version);
            var manifestValue = Required(await ReadAsync(context, new[] { key }, SettingType.Json), key);
            var manifest = ReadManifest(manifestValue, version);
            var resources = manifest.Resources().ToArray();
            var response = await ReadAsync(context, resources.Select(resource => resource.Key), SettingType.Json);
            var values = ReadResources(resources, response.Configs.Settings);
            var definition = manifest.Compose(values);
            lock (_gate)
            {
                if (_definitions.TryGetValue(id, out var existing)) return existing;
                EconomyRules rules;
                try { rules = new EconomyRules(definition); }
                catch (ArgumentException exception) { throw new InvalidDataException("Invalid published economy configuration.", exception); }
                while (_definitions.Count >= CachedVersions) _definitions.Remove(_order.Dequeue());
                _definitions.Add(id, rules);
                _order.Enqueue(id);
                return rules;
            }
        }

        private async Task<SettingsDeliveryResponse> ReadAsync(IExecutionContext context,
            IEnumerable<string> keys, params SettingType[] types)
        {
            // One official SDK request carries all domain keys; no request per course, item or ability.
            var request = new SettingsDeliveryRequest(projectId: context.ProjectId,
                userId: context.PlayerId, customUserId: context.PlayerId,
                environmentId: context.EnvironmentId,
                configType: "settings", key: keys.ToList(), type: types.ToList(), attributes: new RequestAttributes(
                    new UnityAttributes(), new Dictionary<string, string>(), new Dictionary<string, string>()));
            var response = await _api.RemoteConfigSettings.AssignSettingsAsync(context, context.AccessToken, request);
            if (response.Data.Configs?.Settings == null)
                throw new InvalidDataException("Required Remote Config economy data has not been published.");
            return response.Data;
        }

        private static object Required(SettingsDeliveryResponse response, string key) =>
            response.Configs.Settings.TryGetValue(key, out var value) && value != null ? value :
                throw new InvalidDataException("Required Remote Config resource is missing: " + key);
    }
}
