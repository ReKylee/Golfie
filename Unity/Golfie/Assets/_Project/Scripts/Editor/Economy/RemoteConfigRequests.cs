using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Api = Unity.RemoteConfig.Editor.RemoteConfigWebApiClient;
using Target = Golfie.Editor.Economy.EconomyResources.Target;

namespace Golfie.Editor.Economy
{
    /// <summary>
    /// Adapts the Editor SDK's shared callbacks to one target-bound operation at a time.
    /// </summary>
    internal static class RemoteConfigRequests
    {
        internal static Task<JObject> FetchSettingsAsync(Target target, CancellationToken token) =>
            SendAsync<JObject>(target, token, (complete, fail) =>
            {
                Api.fetchConfigsFinished += complete;
                Api.FetchConfigs(target.Project, target.EnvironmentId, fail);
            }, complete => Api.fetchConfigsFinished -= complete);

        internal static Task<JArray> FetchSchemasAsync(Target target, string configId, CancellationToken token) =>
            SendAsync<JArray>(target, token, (complete, fail) =>
            {
                Api.fetchSchemasFinished += complete;
                Api.FetchSchemas(target.Project, configId, fail);
            }, complete => Api.fetchSchemasFinished -= complete);

        internal static Task CreateSettingsAsync(Target target, CancellationToken token) =>
            SendAsync<string>(target, token, (complete, fail) =>
            {
                Api.postConfigRequestFinished += complete;
                Api.PostConfig(target.Project, target.EnvironmentId, new JArray(), fail);
            }, complete => Api.postConfigRequestFinished -= complete);

        internal static Task UpdateSettingsAsync(Target target, string configId, JArray entries, CancellationToken token)
        {
            Action written = null;
            return SendAsync<bool>(target, token, (complete, _) =>
            {
                written = () => complete(true);
                Api.settingsRequestFinished += written;
                Api.PutConfig(target.Project, target.EnvironmentId, configId, entries);
            }, _ => Api.settingsRequestFinished -= written);
        }

        private static async Task<T> SendAsync<T>(Target target, CancellationToken token,
            Action<Action<T>, Action<Exception>> send, Action<Action<T>> unsubscribe)
        {
            target.Check();
            token.ThrowIfCancellationRequested();
            if (!Api.webRequestsAreDone) throw new InvalidOperationException("Another Remote Config request is running.");
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Completed(T response) => completion.TrySetResult(response);
            void Failed(long code, string reason) => completion.TrySetException(
                new InvalidOperationException($"Remote Config request failed ({code}) {reason}"));

            Api.rcRequestFailed += Failed;
            try
            {
                using var registration = token.Register(() => completion.TrySetCanceled());
                send(Completed, error => completion.TrySetException(error));
                var result = await completion.Task;
                target.Check();
                token.ThrowIfCancellationRequested();
                return result;
            }
            finally
            {
                unsubscribe(Completed);
                Api.rcRequestFailed -= Failed;
            }
        }
    }
}
