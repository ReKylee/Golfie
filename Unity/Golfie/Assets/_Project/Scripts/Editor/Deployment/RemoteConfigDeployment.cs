using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.DeploymentApi.Editor;
using UnityEditor;
using Domains = Golfie.Contracts.EconomyResources;
using static Golfie.Editor.Economy.EconomyResources;

namespace Golfie.Editor.Economy
{
    /// <summary>
    /// Keeps Unity's Remote Config assets and commands, replacing only the write that drops Template IDs.
    /// </summary>
    internal sealed class RemoteConfigDeployment : DeploymentProvider
    {
        public override string Service { get; }
        public override Command ValidateCommand { get; }
        public override Command DeployCommand { get; } = new Publish();

        private RemoteConfigDeployment(DeploymentProvider provider) : base(provider.DeploymentItems, provider.Commands)
        {
            Service = provider.Service;
            ValidateCommand = provider.ValidateCommand;
        }

        [InitializeOnLoadMethod]
        private static void Register() => EditorApplication.delayCall += UseReviewedPublication;

        private static void UseReviewedPublication()
        {
            // Unity registers the provider during Editor initialization. Its view supports Remove and Add only.
            var providers = Deployments.Instance.DeploymentProviders;
            var original = providers.FirstOrDefault(provider => provider.Service == "Remote Config");
            if (original == null || original is RemoteConfigDeployment) return;
            providers.Remove(original);
            providers.Add(new RemoteConfigDeployment(original));
        }

        private sealed class Publish : Command
        {
            public override string Name => "Deploy";

            public override async Task ExecuteAsync(IEnumerable<IDeploymentItem> items, CancellationToken cancellationToken)
            {
                var selected = items.ToArray();
                // Deploy Selected On Play invokes every provider, including those with no selected items.
                if (selected.Length == 0) return;
                try
                {
                    var window = Deployments.Instance.DeploymentWindow;
                    if (window is not EditorWindow || window.GetCurrentDeployment()?.DeploymentList is not { } scope ||
                        selected.Any(item => !scope.Contains(item)))
                        throw new InvalidOperationException("Review Remote Config changes in Services > Deployment or Services > Golfie.");

                    await PublishAsync(selected, cancellationToken);
                    foreach (var item in selected) item.Status = DeploymentStatus.UpToDate;
                }
                catch (Exception error)
                {
                    foreach (var item in selected)
                    {
                        item.Status = DeploymentStatus.FailedToDeploy;
                        item.SetStatusDetail(error.Message);
                    }
                    throw;
                }
            }

            private static async Task PublishAsync(IDeploymentItem[] selected, CancellationToken token)
            {
                var target = await Target.CaptureAsync();
                var settings = await RemoteConfigRequests.FetchSettingsAsync(target, token);
                var local = ReadAll();
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in selected)
                {
                    string key = Path.GetFileNameWithoutExtension(item.Path);
                    if (Require(local, key).Path != item.Path.Replace('\\', '/'))
                        throw new InvalidOperationException("Select the authored Remote Config file for " + key + ".");
                    keys.Add(key);
                }

                var plan = PlanPublish(local, ReadRemoteConfig(settings));
                if (plan.Writes.Count == 0)
                {
                    await EconomyTemplates.VerifyAsync(target, settings, plan.Keys, token);
                    CheckSources(plan.SourceText);
                    return;
                }

                // The reviewed economy is one consistent set. Never publish an unchecked local change.
                foreach (string key in plan.Writes.Keys)
                    if (Domains.IsActive(key) && !keys.Contains(key))
                        throw new InvalidOperationException($"Select the other changed domain {key} or revert its local edit before deploying.");

                if (plan.ChangesShop && (await IapPublication.ChangesAsync(plan, target, token)).Count != 0)
                    throw new InvalidOperationException("Deploy the changed IAP listings first or publish through Services > Golfie.");

                string review = string.Join("\n", plan.Writes.Select(pair =>
                    $"{plan.ActionFor(pair, out _)} {pair.Key} / v{pair.Value["Version"]}"));
                if (!EditorUtility.DisplayDialog("Publish to " + target.EnvironmentName, review, "Publish", "Cancel"))
                    throw new OperationCanceledException("Publication canceled.");
                if (await EconomyPublication.ApplyAsync(plan, target, false, token)) return;
                EconomyConfigWindow.ShowPendingPublication(plan, target);
                throw new InvalidOperationException("Unity accepted the write. Use Verify latest in Services > Golfie to confirm it.");
            }
        }
    }
}
