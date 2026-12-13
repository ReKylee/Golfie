using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Unity.RemoteConfig.Editor;
using Unity.Services.Core.Editor.Environments;
using Unity.Services.DeploymentApi.Editor;
using UnityEditor;

namespace Golfie.Editor.Economy
{
    public static partial class EconomyResources
    {
        internal readonly struct Target
        {
            internal readonly string Project, EnvironmentId, EnvironmentName;

            internal Target(string project, string id, string name)
            {
                Project = project;
                EnvironmentId = id;
                EnvironmentName = name;
            }

            internal static async Task<Target> CaptureAsync()
            {
                var environments = EnvironmentsApi.Instance;
                var validation = await environments.ValidateEnvironmentAsync();
                if (validation.Failed) throw new InvalidOperationException(validation.ErrorMessage);
                var target = new Target(Deployments.Instance.ProjectIdProvider.ProjectId,
                    environments.ActiveEnvironmentId?.ToString(), environments.ActiveEnvironmentName);
                if (string.IsNullOrWhiteSpace(target.Project) || string.IsNullOrWhiteSpace(target.EnvironmentId) || string.IsNullOrWhiteSpace(target.EnvironmentName))
                    throw new InvalidOperationException("Link the Unity project and select an environment in Services > Deployment.");
                target.Check();
                return target;
            }

            internal void Check()
            {
                var environments = EnvironmentsApi.Instance;
                if (CloudProjectSettings.projectId != Project || Deployments.Instance.ProjectIdProvider.ProjectId != Project ||
                    Deployments.Instance.EnvironmentProvider.Current != EnvironmentId || environments.ActiveEnvironmentId?.ToString() != EnvironmentId ||
                    environments.ActiveEnvironmentName != EnvironmentName)
                    throw new InvalidOperationException("The Unity project or environment changed. Compare again before continuing.");
            }
        }

        internal static async Task<Dictionary<string, JToken>> FetchRemoteAsync(Target target, CancellationToken cancellation) =>
            ReadRemoteConfig(await FetchSettingsAsync(target, cancellation));

        internal static async Task<JObject> FetchSettingsAsync(Target target, CancellationToken cancellation)
        {
            // The SDK broadcasts results without a request ID. Do not subscribe mid-request.
            if (!RemoteConfigWebApiClient.webRequestsAreDone)
                throw new InvalidOperationException("A Remote Config request is in progress. Retry when it finishes.");
            cancellation.ThrowIfCancellationRequested();
            target.Check();

            var completion = new TaskCompletionSource<JObject>();
            void Completed(JObject config) => completion.TrySetResult(config);
            void Failed(long code, string message) => completion.TrySetException(
                new InvalidOperationException($"Remote Config read failed ({code}): {message}"));
            void ParseFailed(Exception error) => completion.TrySetException(error);

            RemoteConfigWebApiClient.fetchConfigsFinished += Completed;
            RemoteConfigWebApiClient.rcRequestFailed += Failed;
            try
            {
                using (cancellation.Register(() => completion.TrySetCanceled()))
                {
                    cancellation.ThrowIfCancellationRequested();
                    RemoteConfigWebApiClient.FetchConfigs(target.Project, target.EnvironmentId, ParseFailed);
                    var config = await completion.Task;
                    cancellation.ThrowIfCancellationRequested();
                    target.Check();
                    return config;
                }
            }
            finally
            {
                RemoteConfigWebApiClient.fetchConfigsFinished -= Completed;
                RemoteConfigWebApiClient.rcRequestFailed -= Failed;
            }
        }

        /// <summary>
        /// Updates the active domains and their retained terms in one native settings request.
        /// The 4.3 Deployment DTO omits schemaId, so preserve the full settings objects on updates.
        /// </summary>
        internal static async Task<bool> PublishAsync(PublishPlan plan, Target target, CancellationToken cancellation)
        {
            var settings = await FetchSettingsAsync(target, cancellation);
            string id = EconomyTemplates.ConfigId(settings, target);
            var entries = (JArray)settings["value"];
            var schemas = await EconomyTemplates.SubmitAsync(target, id, null, cancellation);
            var comparison = EconomyTemplates.Compare(entries, schemas, plan.Keys, allowNew: true);
            comparison.RequireMatch();
            foreach (string key in plan.Keys)
            {
                comparison.Published.TryGetValue(key, out var entry);
                plan.Remote.TryGetValue(key, out var prior);
                if (!JToken.DeepEquals(entry?["value"], prior))
                    throw new InvalidOperationException(key + " changed remotely. Compare again.");
                if (!plan.Writes.TryGetValue(key, out var value)) continue;
                if (entry == null)
                {
                    entry = new JObject { ["key"] = key, ["type"] = "json", ["schemaId"] = comparison.Bindings[key] };
                    entries.Add(entry);
                }
                entry["value"] = value;
            }
            if (plan.Writes.Count == 0) return true;
            CheckSources(plan.SourceText);
            await EconomyTemplates.SubmitAsync(target, id, entries, cancellation);

            return await VerifyPublicationAsync(plan, target, cancellation, schemas);
        }

        // A successful PUT can be followed by a stale read. Keep the preview available for a
        // read-only recheck instead of resending a write or refreshing on a timer.
        internal static async Task<bool> VerifyPublicationAsync(PublishPlan plan, Target target,
            CancellationToken cancellation, JArray schemas = null)
        {
            var settings = await FetchSettingsAsync(target, cancellation);
            string id = EconomyTemplates.ConfigId(settings, target);
            schemas ??= await EconomyTemplates.SubmitAsync(target, id, null, cancellation);
            var comparison = EconomyTemplates.Compare((JArray)settings["value"], schemas, plan.Keys);
            foreach (string key in plan.Keys)
            {
                comparison.Published.TryGetValue(key, out var entry);
                var value = entry?["value"];
                plan.Remote.TryGetValue(key, out var before);
                if (plan.Writes.TryGetValue(key, out var expected))
                {
                    if (SameValue(key, expected, value)) continue;
                    if (JToken.DeepEquals(before, value)) return false;
                }
                else if (JToken.DeepEquals(value, before)) continue;
                throw new InvalidOperationException(key + " changed remotely during publication. Compare again.");
            }
            comparison.RequireMatch();
            return true;
        }

        internal static async Task DeployOverrideAsync(string path, PublishPlan plan, Target target, CancellationToken cancellation)
        {
            target.Check();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var deployments = Deployments.Instance;
            if (deployments.DeploymentWindow == null) throw new InvalidOperationException("The Unity Deployment package is not ready.");
            deployments.DeploymentWindow.OpenWindow();
            await Task.Yield();
            cancellation.ThrowIfCancellationRequested();
            // Opening the window replaces Unity's placeholder implementation.
            var window = deployments.DeploymentWindow;
            if (window.GetCurrentDeployment() != null)
                throw new InvalidOperationException("Another Unity deployment is running. Wait for it to finish.");
            CheckSources(plan.SourceText);
            var items = window.GetFromFiles(new[] { path });
            if (items.Count != 1 || items[0] == null)
                throw new InvalidOperationException("Unity could not import " + path + ".");

            // GameOverridesDeployCommand captures the active environment and project on entry.
            target.Check();
            var result = await window.Deploy(items, cancellation);
            target.Check();
            if (result.Deployed.Count != 1 || items[0].Status.MessageSeverity == SeverityLevel.Error)
                throw new InvalidOperationException("Unity could not deploy " + path + ". See Services > Deployment for details.");
        }
    }
}
