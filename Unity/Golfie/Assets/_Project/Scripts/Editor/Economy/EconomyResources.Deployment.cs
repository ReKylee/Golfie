using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Services.Core.Editor;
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

        /// <summary>
        /// Authenticates requests to Unity Services using the signed-in Editor user.
        /// The caller disposes the client after the authoring operation.
        /// </summary>
        internal static async Task<HttpClient> OpenAdminClientAsync()
        {
            string token = await new AccessTokens().GetServicesGatewayTokenAsync();
            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
            {
                BaseAddress = new Uri("https://services.api.unity.com/")
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        /// <summary>
        /// Reads the target's Game Overrides through the same gateway as Unity Services Tooling.
        /// Its deployment client is internal and drops enabled state and priority on import.
        /// </summary>
        internal static async Task<JArray> FetchCampaignsAsync(Target target, CancellationToken cancellation)
        {
            target.Check();
            cancellation.ThrowIfCancellationRequested();
            using var client = await OpenAdminClientAsync();
            target.Check();
            string url = "remote-config/v1/projects/" +
                Uri.EscapeDataString(target.Project) + "/environments/" + Uri.EscapeDataString(target.EnvironmentId) + "/campaigns";
            using var response = await client.GetAsync(url, cancellation);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"Reading Game Overrides in {target.EnvironmentName} failed (HTTP {(int)response.StatusCode}).");
            var result = ParseObject(await response.Content.ReadAsStringAsync());
            target.Check();
            cancellation.ThrowIfCancellationRequested();
            if (result["campaigns"] is not JArray campaigns)
                throw new InvalidDataException("Unity returned an invalid Game Overrides response.");
            foreach (var campaign in campaigns)
                if (campaign.Value<string>("environmentId") != target.EnvironmentId ||
                    campaign.Value<string>("projectId") != target.Project)
                    throw new InvalidDataException("A Game Override belongs to a different project or environment.");
            return campaigns;
        }

        internal static async Task<Dictionary<string, JToken>> FetchRemoteAsync(Target target, CancellationToken cancellation) =>
            ReadRemoteConfig(await RemoteConfigRequests.FetchSettingsAsync(target, cancellation));

        // Services Tooling 1.5.1 drops schemaId when converting .ugo entries to JsonSetting.
        // The Admin API enforces each Template only when the variant explicitly carries that ID.
        internal static async Task<HttpResponseMessage> WriteOverrideAsync(HttpClient client, Target target,
            JObject payload, string existingId, CancellationToken token)
        {
            target.Check();
            using var body = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
            string path = CampaignPath(target);
            return existingId == null
                ? await client.PostAsync(path, body, token)
                : await client.PutAsync(path + "/" + Guid.Parse(existingId), body, token);
        }

        internal static string CampaignPath(Target target) =>
            "remote-config/v1/projects/" + Uri.EscapeDataString(target.Project) + "/campaigns";

        internal static async Task VerifyOverrideAsync(HttpClient client, Target target, JObject payload, Guid id,
            CancellationToken cancellation)
        {
            target.Check();
            using var read = await client.GetAsync(CampaignPath(target) + "/" + id, cancellation);
            target.Check();
            if (!read.IsSuccessStatusCode)
                throw new InvalidOperationException($"Game Override submitted but verification failed (HTTP {(int)read.StatusCode}). Check Unity before redeploying.");
            var saved = ParseObject(await read.Content.ReadAsStringAsync());
            target.Check();
            cancellation.ThrowIfCancellationRequested();
            if (saved.Value<string>("projectId") != target.Project || saved.Value<string>("id") != id.ToString() ||
                !Campaign.Matches(payload, saved))
                throw new InvalidDataException("Unity has not confirmed the submitted Game Override and its Template bindings. No player notification was scheduled.");
        }
    }
}
