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
    /// Reuses Google's access-token cache and HTTP clients. The next request after expiry checks for rotated secrets.
    /// </summary>
    public sealed partial class GooglePlayServices : IDisposable
    {
        private readonly IGameApiClient _api;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private string _environment;
        private DateTimeOffset _expiresAt;
        private GooglePlayVerification _verification, _retired;
        private string _settingsHash;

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
                if (policy.AcceptTestPurchases && RequestFingerprint.RequiresIntegrity(context.EnvironmentId))
                    throw new InvalidOperationException("Test purchases are restricted to the development environment.");
                var credential = ReadCredential(credentialsTask.Result.Value)
                    .CreateScoped(AndroidPublisherService.Scope.Androidpublisher, PlayIntegrityService.Scope.Playintegrity);
                var initializer = new BaseClientService.Initializer { HttpClientInitializer = credential, ApplicationName = "Golfie" };
                var next = new GooglePlayVerification(new AndroidPublisherService(initializer),
                    new PlayIntegrityService(initializer), policy);
                // Retain the previous clients until any invocation using them has finished.
                _retired?.Dispose();
                _retired = _verification;
                _verification = next;
                _settingsHash = settingsHash;
                _environment = environment;
                _expiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
                return _verification;
            }
            finally { _gate.Release(); }
        }

        public void Dispose()
        {
            _retired?.Dispose();
            _verification?.Dispose();
            _gate.Dispose();
        }
    }
}
