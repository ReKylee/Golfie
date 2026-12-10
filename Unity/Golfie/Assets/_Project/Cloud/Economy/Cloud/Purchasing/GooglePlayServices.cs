using System;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Google.Apis.AndroidPublisher.v3;
using Google.Apis.PlayIntegrity.v1;
using Google.Apis.Services;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;

namespace Golfie.Cloud
{
    /// <summary>
    /// Reuses Google's access-token cache and HTTP clients. Settings refresh every five minutes,
    /// in addition to Unity Secret Manager's cache lifetime.
    /// </summary>
    public sealed partial class GooglePlayServices
    {
        private readonly IGameApiClient _api;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private string _environment;
        private DateTimeOffset _expiresAt;
        private GooglePlayVerification _verification;
        private string _settingsHash;
        private AndroidPublisherService _publisher, _retiredPublisher;
        private PlayIntegrityService _integrity, _retiredIntegrity;

        public GooglePlayServices(IGameApiClient api) => _api = api;

        internal async Task<GooglePlayVerification> GetAsync(IExecutionContext context)
        {
            await _gate.WaitAsync();
            try
            {
                string environment = context.ProjectId + "/" + context.EnvironmentId;
                if (_verification != null && _environment == environment && DateTimeOffset.UtcNow < _expiresAt)
                    return _verification;
                var credentialsTask = _api.SecretManager.GetSecret(context, "GOLFIE_GOOGLE_CREDENTIALS");
                var policyTask = _api.SecretManager.GetSecret(context, "GOLFIE_PLAY_POLICY");
                await Task.WhenAll(credentialsTask, policyTask);
                string settingsHash = RequestFingerprint.AccountId(credentialsTask.Result.Value + policyTask.Result.Value);
                if (_verification != null && _environment == environment && _settingsHash == settingsHash)
                {
                    _expiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
                    return _verification;
                }
                var policy = ReadPolicy(policyTask.Result.Value);
                var credential = ReadCredential(credentialsTask.Result.Value)
                    .CreateScoped(AndroidPublisherService.Scope.Androidpublisher, PlayIntegrityService.Scope.Playintegrity);
                var initializer = new BaseClientService.Initializer { HttpClientInitializer = credential, ApplicationName = "Golfie" };
                // Keep one retired generation so an invocation already using it can finish (Cloud Code limit: 15 seconds).
                _retiredPublisher?.Dispose();
                _retiredIntegrity?.Dispose();
                _retiredPublisher = _publisher;
                _retiredIntegrity = _integrity;
                _publisher = new AndroidPublisherService(initializer);
                _integrity = new PlayIntegrityService(initializer);
                _verification = new GooglePlayVerification(_publisher, _integrity, policy);
                _settingsHash = settingsHash;
                _environment = environment;
                _expiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
                return _verification;
            }
            finally { _gate.Release(); }
        }


    }
}
