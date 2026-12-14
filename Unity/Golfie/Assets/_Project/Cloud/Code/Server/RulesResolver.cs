using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Contracts;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.RemoteConfig.Model;
using SettingType = Unity.Services.RemoteConfig.Model.SettingsDeliveryRequest.TypeEnum;

namespace Golfie.Cloud
{
    /// <summary>
    /// Game Overrides assigns the active JSON. Only protected attempts can select retired terms.
    /// </summary>
    public sealed partial class RulesResolver
    {
        private const int CacheSize = 16;
        private readonly IGameApiClient _api;
        private readonly Dictionary<(string Scope, string Version), EconomyRules> _cache = new();
        private readonly Queue<(string Scope, string Version)> _order = new();

        private (string Scope, EconomyDefinition Definition) _latest;

        public RulesResolver(IGameApiClient api) => _api = api;

        internal async Task<(EconomyRules Rules, Metadata Assignment, Dictionary<string, long> Deadlines, EconomyRules Round)>
            ActiveAsync(IExecutionContext context, string attempt = null)
        {
            var (active, response, deadlines, cached) = await AssignedAsync(context, attempt);
            var round = attempt == null || attempt == active.Definition.Version ? active :
                cached ?? Resolve(Scope(context), attempt, response.Configs.Settings);
            return (active, response.Metadata, deadlines, round);
        }

        private async Task<(EconomyRules Active, SettingsDeliveryResponse Response,
            Dictionary<string, long> Deadlines, EconomyRules CachedAttempt)> AssignedAsync(
            IExecutionContext context, string attempt, HashSet<string> installed = null)
        {
            string scope = Scope(context);
            var cached = attempt == null ? null : Cached(scope, attempt);
            var response = await ReadAsync(context, cached == null ? attempt : null, installed);
            var assigned = response.Configs.Settings;
            var (version, deadlines) = Assignment(assigned);
            return (Resolve(scope, version, assigned), response, deadlines, cached);
        }

        internal async Task<(SessionInfo Session, EconomyRules Rules)> SessionAsync(IExecutionContext context,
            string[] installedKeys, string attempt)
        {
            // Client hints can suppress response bytes but can never choose an assignment or an archive key.
            var installed = new HashSet<string>(installedKeys, StringComparer.Ordinal);
            var (rules, response, deadlines, cached) = await AssignedAsync(context, attempt, installed);
            bool retained = attempt != null && attempt != rules.Definition.Version;
            var session = new SessionInfo
            {
                Selection = rules.Definition.Version, RetainedSelections = retained ? new[] { attempt } : Array.Empty<string>(),
                AssignmentId = response.Metadata.AssignmentId, ConfigAssignmentHash = response.Metadata.ConfigAssignmentHash,
                Deadlines = deadlines, AssignmentEndsAt = deadlines.Count == 0 ? 0 : deadlines.Values.Min(),
                Resources = new Dictionary<string, string>(StringComparer.Ordinal)
            };

            AddMissing(rules.Definition);
            if (retained && cached != null) AddMissing(cached.Definition);
            else if (retained)
            {
                foreach (string key in attempt.Split(','))
                    if (installed.Add(key))
                        session.Resources.Add(key, Serialize(ReadVersion(response.Configs.Settings, key)));
            }
            return (session, rules);

            void AddMissing(EconomyDefinition definition)
            {
                foreach (var resource in EconomyResources.Enumerate(definition))
                    if (installed.Add(resource.Key))
                        session.Resources.Add(resource.Key, Serialize(resource.Value));
            }
        }

        internal async Task<EconomyRules> VersionAsync(IExecutionContext context, string version)
        {
            string scope = Scope(context);
            if (Cached(scope, version) is { } cached) return cached;
            var available = (await ReadAsync(context, version)).Configs.Settings;
            return Resolve(scope, version, available);
        }

        private EconomyRules Cached(string scope, string version)
        {
            lock (_cache) return _cache.GetValueOrDefault((scope, version));
        }

        private EconomyRules Resolve(string scope, string version, Dictionary<string, object> available)
        {
            lock (_cache)
            {
                var id = (scope, version);
                if (_cache.TryGetValue(id, out var cached)) return cached;

                var previous = _latest.Scope == scope ? _latest.Definition : null;
                var definition = EconomyResources.Resolve(version, (key, _) => ReadVersion(available, key), previous);
                var rules = new EconomyRules(definition);
                if (_order.Count == CacheSize) _cache.Remove(_order.Dequeue());
                _cache.Add(id, rules);
                _order.Enqueue(id);
                _latest = (scope, definition);
                return rules;
            }
        }

        private static string Scope(IExecutionContext context) => context.ProjectId + "/" + context.EnvironmentId;

        private async Task<SettingsDeliveryResponse> ReadAsync(IExecutionContext context, string attempt,
            HashSet<string> installed = null)
        {
            // Request live JSON and any cold, protected attempt terms in one targeted delivery.
            var keys = new List<string> { EconomyResources.ActivePrefix };
            if (attempt != null)
                foreach (string key in attempt.Split(','))
                    if (installed == null || !installed.Contains(key)) keys.Add(EconomyResources.ArchiveKey(key));

            var request = new SettingsDeliveryRequest(projectId: context.ProjectId,
                userId: context.PlayerId, customUserId: context.PlayerId,
                environmentId: context.EnvironmentId, key: keys, type: new List<SettingType> { SettingType.Json },
                attributes: new RequestAttributes(new UnityAttributes(),
                    new Dictionary<string, string>(), new Dictionary<string, string>()));
            var response = await _api.RemoteConfigSettings.AssignSettingsAsync(context, context.AccessToken, request);
            if (response.Data.Configs?.Settings == null)
                throw new InvalidDataException("Required Remote Config economy data has not been published.");
            return response.Data;
        }
    }
}
