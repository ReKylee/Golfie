using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.RemoteConfig.Editor;
using Domains = Golfie.Contracts.EconomyResources;
using Target = Golfie.Editor.Economy.EconomyResources.Target;

namespace Golfie.Editor.Economy
{
    /// <summary>
    /// Compares the local Draft 7 schemas with the Templates on one Remote Config settings document.
    /// </summary>
    internal static class EconomyTemplates
    {
        internal sealed class Comparison
        {
            internal readonly Dictionary<string, JToken> Published;
            internal readonly Dictionary<string, JObject> Missing = new(StringComparer.Ordinal);
            internal readonly Dictionary<string, string> Bindings = new(StringComparer.Ordinal);
            internal readonly Dictionary<string, string> Unbound = new(StringComparer.Ordinal);
            internal readonly List<string> Conflicts = new();
            internal readonly List<string> Rows = new();

            internal Comparison(JArray entries) =>
                Published = entries.ToDictionary(entry => entry.Value<string>("key"), StringComparer.Ordinal);

            internal string Report => string.Join("\n", Conflicts.Concat(Rows));

            internal void RequireMatch()
            {
                if (Conflicts.Count != 0 || Missing.Count != 0 || Unbound.Count != 0)
                    throw new InvalidOperationException("Resolve Remote Config Template differences before activation.\n" + Report);
            }
        }

        internal static Task<string> CompareAsync(Target target, CancellationToken cancellation) =>
            InspectAsync(target, false, cancellation);

        internal static Task<string> RegisterAsync(Target target, CancellationToken cancellation, bool create = false) =>
            InspectAsync(target, true, cancellation, create);

        internal static async Task VerifyAsync(Target target, JObject settings, IEnumerable<string> resourceKeys,
            CancellationToken cancellation)
        {
            string id = ConfigId(settings, target);
            var schemas = await SubmitAsync(target, id, null, cancellation);
            Compare((JArray)settings["value"], schemas, resourceKeys).RequireMatch();
        }

        internal static string ConfigId(JObject settings, Target target)
        {
            string id = settings.Value<string>("id");
            if (string.IsNullOrWhiteSpace(id) || settings.Value<string>("type") != "settings" ||
                settings.Value<string>("environmentId") != target.EnvironmentId ||
                settings.Value<string>("projectId") != target.Project || settings["value"] is not JArray)
                throw new InvalidDataException("Open Schemas and register Templates in the selected project and environment first.");
            return id;
        }

        private static async Task<string> InspectAsync(Target target, bool register, CancellationToken cancellation, bool create = false)
        {
            var settings = await EconomyResources.FetchSettingsAsync(target, cancellation);
            if (!settings.HasValues)
            {
                if (!register) return "No Remote Config settings exist in " + target.EnvironmentName + ".";
                await SubmitAsync(target, null, new JArray(), cancellation);
                settings = await EconomyResources.FetchSettingsAsync(target, cancellation);
            }
            string configId = ConfigId(settings, target);
            var entries = (JArray)settings["value"];
            var schemas = await ReadSchemasAsync();
            var comparison = Compare(entries, schemas);
            if (!register) return comparison.Report;
            if (comparison.Conflicts.Count != 0) throw new InvalidOperationException(comparison.Report);

            if (comparison.Missing.Count > 0)
            {
                if (!create)
                    return "Create the missing Templates on the Dashboard first.\n" + comparison.Report;
                await CreateAsync(target, configId, comparison.Missing.Values, cancellation);
                // The SDK assigns an opaque id for binding. A schema URI identifies its contents only.
                schemas = await ReadSchemasAsync();
                comparison = Compare(entries, schemas);
                if (comparison.Missing.Count != 0 || comparison.Conflicts.Count != 0)
                    throw new InvalidOperationException(comparison.Report);
            }
            if (comparison.Unbound.Count == 0) return comparison.Report;

            // PutConfig replaces all settings. Preserve unrelated values and reject stale snapshots.
            var latest = await EconomyResources.FetchSettingsAsync(target, cancellation);
            if (!JToken.DeepEquals(settings, latest))
                throw new InvalidOperationException("Remote Config changed during registration. Compare again.");
            foreach (var pair in comparison.Unbound)
                comparison.Published[pair.Key]["schemaId"] = pair.Value;
            await SubmitAsync(target, configId, entries, cancellation);

            var updated = await EconomyResources.FetchSettingsAsync(target, cancellation);
            if (updated.Value<string>("id") != configId || updated["value"] is not JArray values)
                throw new InvalidDataException("The Remote Config document changed during registration.");
            comparison = Compare(values, schemas, comparison.Unbound.Keys);
            if (comparison.Conflicts.Count == 0 && comparison.Unbound.Count > 0)
                return "Unity accepted the associations. The readback still shows earlier values. Select Verify latest to check again.";
            comparison.RequireMatch();
            return comparison.Report;

            Task<JArray> ReadSchemasAsync() => SubmitAsync(target, configId, null, cancellation);
        }

        internal static Comparison Compare(JArray entries, JArray schemas, IEnumerable<string> resourceKeys = null, bool allowNew = false)
        {
            var registered = new Dictionary<string, (string Id, JObject Value)>(StringComparer.Ordinal);
            foreach (var schema in schemas)
            {
                if (schema["value"] is not JObject value || string.IsNullOrWhiteSpace(schema.Value<string>("id")) ||
                    string.IsNullOrWhiteSpace(value.Value<string>("$id")))
                    throw new InvalidDataException("Unity returned a Template without an identifier or schema.");
                registered.Add(value.Value<string>("$id"), (schema.Value<string>("id"), value));
            }

            var comparison = new Comparison(entries);
            var templates = new EconomySchema();

            var keys = resourceKeys ?? Directory.EnumerateFiles(EconomyResources.Root, "*.rc", SearchOption.AllDirectories)
                .Select(Path.GetFileNameWithoutExtension).Concat(comparison.Published.Keys.Where(key =>
                key.StartsWith("archive_", StringComparison.Ordinal) || Domains.IsActive(key)));
            foreach (string key in keys.Distinct().OrderBy(key => key, StringComparer.Ordinal))
            {
                var template = templates.For(key);
                string uri = template.Value<string>("$id");
                string label = key + " / " + template.Value<string>("title");
                comparison.Published.TryGetValue(key, out var setting);
                if (setting != null && (setting.Value<string>("type") != "json" || setting["value"] is not JObject))
                {
                    comparison.Conflicts.Add(label + " must be a JSON object.");
                    continue;
                }
                string bound = setting?.Value<string>("schemaId");
                if (!registered.TryGetValue(uri, out var remote))
                {
                    if (!string.IsNullOrEmpty(bound))
                        comparison.Conflicts.Add(label + " already uses another Template (" + bound + ").");
                    else
                    {
                        comparison.Missing.TryAdd(uri, template);
                        comparison.Rows.Add(label + " needs a new Template.");
                    }
                }
                else if (!JToken.DeepEquals(template, remote.Value))
                    comparison.Conflicts.Add(label + " has different constraints under the same URI " + uri + ".");
                else if (setting == null)
                {
                    if (resourceKeys != null && !allowNew) comparison.Conflicts.Add(label + " is missing from Remote Config.");
                    else
                    {
                        comparison.Bindings.Add(key, remote.Id);
                        comparison.Rows.Add(label + " is ready to publish.");
                    }
                }
                else if (string.IsNullOrEmpty(bound))
                {
                    comparison.Unbound.Add(key, remote.Id);
                    comparison.Rows.Add(label + " needs an association.");
                }
                else if (bound != remote.Id)
                    comparison.Conflicts.Add(label + " already uses another Template (" + bound + ").");
                else comparison.Rows.Add(label + " matches.");
            }
            return comparison;
        }

        // Remote Config 4.3 exposes schema reads and settings writes, but no schema creation call.
        private static async Task CreateAsync(Target target, string configId, IEnumerable<JObject> templates,
            CancellationToken cancellation)
        {
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", TemplateCredentials.Read());
            string url = "https://services.api.unity.com/remote-config/v1/projects/" +
                Uri.EscapeDataString(target.Project) + "/configs/" + Uri.EscapeDataString(configId) + "/schemas";
            foreach (var template in templates)
            {
                target.Check();
                using var body = new StringContent(template.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using var response = await client.PostAsync(url, body, cancellation);
                target.Check();
                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException($"Creating {template["title"]} failed (HTTP {(int)response.StatusCode}).");
            }
        }

        internal static async Task<JArray> SubmitAsync(Target target, string configId, JArray bindings,
            CancellationToken cancellation)
        {
            target.Check();
            cancellation.ThrowIfCancellationRequested();
            if (!RemoteConfigWebApiClient.webRequestsAreDone)
                throw new InvalidOperationException("Another Remote Config request is running.");
            var completion = new TaskCompletionSource<JArray>();
            void Read(JArray schemas) => completion.TrySetResult(schemas);
            void Written() => completion.TrySetResult(null);
            void Created(string _) => Written();
            void Failed(long code, string reason) => completion.TrySetException(
                new InvalidOperationException($"Remote Config Template request failed ({code}) {reason}"));

            RemoteConfigWebApiClient.rcRequestFailed += Failed;
            try
            {
                if (bindings == null)
                {
                    RemoteConfigWebApiClient.fetchSchemasFinished += Read;
                    RemoteConfigWebApiClient.FetchSchemas(target.Project, configId, error => completion.TrySetException(error));
                }
                else if (configId == null)
                {
                    RemoteConfigWebApiClient.postConfigRequestFinished += Created;
                    RemoteConfigWebApiClient.PostConfig(target.Project, target.EnvironmentId, bindings,
                        error => completion.TrySetException(error));
                }
                else
                {
                    RemoteConfigWebApiClient.settingsRequestFinished += Written;
                    RemoteConfigWebApiClient.PutConfig(target.Project, target.EnvironmentId, configId, bindings);
                }
                using var registration = cancellation.Register(() => completion.TrySetCanceled());
                var result = await completion.Task;
                target.Check();
                cancellation.ThrowIfCancellationRequested();
                return result;
            }
            finally
            {
                RemoteConfigWebApiClient.fetchSchemasFinished -= Read;
                RemoteConfigWebApiClient.settingsRequestFinished -= Written;
                RemoteConfigWebApiClient.postConfigRequestFinished -= Created;
                RemoteConfigWebApiClient.rcRequestFailed -= Failed;
            }
        }
    }
}
