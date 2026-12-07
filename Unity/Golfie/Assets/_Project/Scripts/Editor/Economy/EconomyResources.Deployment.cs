using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Save;
using Newtonsoft.Json.Linq;
using Unity.RemoteConfig.Editor;
using Unity.Services.Core.Editor.Environments;
using Unity.Services.DeploymentApi.Editor;
using Unity.Services.RemoteConfig.Editor.Authoring.Core.Model;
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
                CheckSelection();
                if (Deployments.Instance.EnvironmentProvider.Current != EnvironmentId)
                    throw new InvalidOperationException("The deployment environment changed. Compare again before continuing.");
            }

            internal void CheckSelection()
            {
                var environments = EnvironmentsApi.Instance;
                if (CloudProjectSettings.projectId != Project || Deployments.Instance.ProjectIdProvider.ProjectId != Project ||
                    environments.ActiveEnvironmentId?.ToString() != EnvironmentId || environments.ActiveEnvironmentName != EnvironmentName)
                    throw new InvalidOperationException("The Unity project or environment changed. Compare again before continuing.");
            }
        }

        private sealed class DeploymentEnvironment : IEnvironmentProvider
        {
            private readonly Target _target;
            internal DeploymentEnvironment(Target target) => _target = target;
            public string Current { get { _target.CheckSelection(); return _target.EnvironmentId; } }
        }

        internal static async Task<Dictionary<string, JToken>> FetchRemoteAsync(Target target, CancellationToken cancellation)
        {
            target.Check();
            // The SDK queues requests and broadcasts their results through static events.
            while (!RemoteConfigWebApiClient.webRequestsAreDone) await Task.Delay(50, cancellation);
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
                    return ReadRemoteConfig(config);
                }
            }
            finally
            {
                RemoteConfigWebApiClient.fetchConfigsFinished -= Completed;
                RemoteConfigWebApiClient.rcRequestFailed -= Failed;
            }
        }

        internal static async Task PublishAsync(PublishPlan plan, Target target, CancellationToken cancellation)
        {
            target.Check();
            CheckSources(plan.SourceText);
            var current = PlanPublish(ReadAll(), await FetchRemoteAsync(target, cancellation), plan.Version);
            CheckSources(plan.SourceText);
            await DeployPaths(current.DomainPaths, target, cancellation);
            var afterDomains = PlanPublish(ReadAll(), await FetchRemoteAsync(target, cancellation), plan.Version);
            if (afterDomains.DomainPaths.Length > 0) throw new InvalidOperationException("Some domain resources were not published. The manifest was not published.");
            CheckSources(plan.SourceText);
            if (afterDomains.ManifestPath != null) await DeployPaths(new[] { afterDomains.ManifestPath }, target, cancellation);
            var completed = PlanPublish(ReadAll(), await FetchRemoteAsync(target, cancellation), plan.Version);
            if (completed.HasChanges) throw new InvalidOperationException("Publication was incomplete. The active version was not changed.");
        }

        internal static async Task ActivateAsync(int version, Target target, CancellationToken cancellation)
        {
            var local = ReadAll();
            var plan = PlanPublish(local, await FetchRemoteAsync(target, cancellation), version);
            if (plan.HasChanges) throw new InvalidOperationException("Publish this version's resources and manifest before activating it.");
            target.Check();
            CheckSources(plan.SourceText);
            var active = Require(local, SaveKeys.ConfigKey);
            await WriteAsync(active, version, File.ReadAllText(active.File.Path), cancellation);
            target.Check();
            await DeployPaths(new[] { active.File.Path }, target, cancellation);
            var remote = await FetchRemoteAsync(target, cancellation);
            if (!remote.TryGetValue(SaveKeys.ConfigKey, out var value) || value.ToObject<int>() != version)
                throw new InvalidOperationException("The active version could not be verified. Check Services > Deployment.");
        }

        internal static async Task PublishSettingAsync(RemoteConfigEntry entry, Target target, CancellationToken cancellation)
        {
            if (entry.Key != IntegrityKey) throw new ArgumentException("This is not an operational setting.");
            if (!(bool)ReadValue(entry) && target.EnvironmentName != "development")
                throw new InvalidOperationException("Integrity can only be disabled in the development environment.");
            ValidateEntry(entry);
            target.Check();
            await DeployPaths(new[] { entry.File.Path }, target, cancellation);
            var remote = await FetchRemoteAsync(target, cancellation);
            if (!remote.TryGetValue(entry.Key, out var value) || !SameValue(entry.Key, Token(entry.Value), value))
                throw new InvalidOperationException("The operational setting could not be verified after publication.");
        }

        private static async Task DeployPaths(IReadOnlyList<string> paths, Target target, CancellationToken cancellation)
        {
            if (paths.Count == 0) return;
            target.Check();
            foreach (string path in paths) AssetDatabase.ImportAsset(path);
            var deployments = Deployments.Instance;
            if (deployments.DeploymentWindow == null) throw new InvalidOperationException("The Unity Deployment package is not ready.");
            deployments.DeploymentWindow.OpenWindow();
            await Task.Yield();
            target.Check();
            var window = deployments.DeploymentWindow;
            if (window.GetCurrentDeployment() != null) throw new InvalidOperationException("Another Unity deployment is running. Wait for it to finish.");
            var items = window.GetFromFiles(paths);
            if (items.Count != paths.Count || items.Any(item => item == null))
                throw new InvalidOperationException("Unity could not import every selected Remote Config file.");
            var originalEnvironment = deployments.EnvironmentProvider;
            var capturedEnvironment = new DeploymentEnvironment(target);
            deployments.EnvironmentProvider = capturedEnvironment;
            try
            {
                // The RC handler reads this provider again before PUT and ignores cancellation.
                var result = await window.Deploy(items, cancellation);
                target.Check();
                if (result.Deployed.Count != paths.Count || items.Any(item => item.Status.MessageSeverity == SeverityLevel.Error))
                    throw new InvalidOperationException("Unity reported a deployment failure. See Services > Deployment for the affected resource.");
            }
            finally
            {
                if (ReferenceEquals(deployments.EnvironmentProvider, capturedEnvironment))
                    deployments.EnvironmentProvider = originalEnvironment;
            }
        }

    }
}
