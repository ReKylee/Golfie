using System;
using System.Threading;
using System.Threading.Tasks;
#if UNITY_ANDROID && !UNITY_EDITOR
using Google.Play.Common;
using Google.Play.Integrity;
#endif

namespace Golfie.Purchasing
{
    public interface IIntegrityService
    {
        Task<string> RequestAsync(string requestHash);
    }

    /// <summary>
    /// Shares a prepared Standard Integrity provider across the account and purchase services.
    /// Proofs are single-request values and never enter the save or the retry queue.
    /// </summary>
    public sealed class PlayIntegrity : IIntegrityService
    {
        private readonly long _projectNumber;
#if UNITY_ANDROID && !UNITY_EDITOR
        private StandardIntegrityManagerV2 _manager;
        private Task<StandardIntegrityManagerV2.StandardIntegrityTokenProvider> _preparing;
#endif

        public PlayIntegrity(long projectNumber) => _projectNumber = projectNumber;

        public Task<string> RequestAsync(string requestHash)
        {
            if (_projectNumber <= 0)
                throw new InvalidOperationException("Configure the Google Cloud project number.");
#if UNITY_ANDROID && !UNITY_EDITOR
            return RequestTokenAsync(requestHash);
#else
            throw new PlatformNotSupportedException("Play Integrity requires an Android installation from Google Play.");
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private async Task<string> RequestTokenAsync(string requestHash)
        {
            _manager ??= new StandardIntegrityManagerV2();
            try { return await RequestOnceAsync(requestHash); }
            catch (IntegrityFailure error) when (error.Code == StandardIntegrityErrorCode.IntegrityTokenProviderInvalid)
            {
                // Only Google's explicit provider invalidation permits re-preparing and trying again.
                return await RequestOnceAsync(requestHash);
            }
        }

        private async Task<string> RequestOnceAsync(string requestHash)
        {
            var preparation = _preparing ??= Await(_manager.PrepareIntegrityToken(
                new PrepareIntegrityTokenRequest(_projectNumber)));
            try
            {
                var provider = await preparation;
                var proof = await Await(provider.Request(new StandardIntegrityTokenRequest(requestHash)));
                if (string.IsNullOrWhiteSpace(proof.Token)) throw new InvalidOperationException("Google Play returned no proof.");
                return proof.Token;
            }
            catch (Exception error) when (!preparation.IsCompletedSuccessfully ||
                error is IntegrityFailure { Code: StandardIntegrityErrorCode.IntegrityTokenProviderInvalid })
            {
                if (_preparing == preparation) _preparing = null;
                throw;
            }
        }

        private static async Task<T> Await<T>(PlayAsyncOperation<T, StandardIntegrityError> operation)
        {
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Completed(PlayAsyncOperation<T, StandardIntegrityError> result)
            {
                operation.Completed -= Completed;
                if (result.IsSuccessful) completion.TrySetResult(result.GetResult());
                else
                {
                    using var error = result.Error;
                    completion.TrySetException(new IntegrityFailure(error.ErrorCode));
                }
            }

            operation.Completed += Completed;
            // Keep completion attached after a timeout so a late native error is disposed.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            using var registration = timeout.Token.Register(() =>
                completion.TrySetException(new TimeoutException("Google Play integrity timed out.")));
            return await completion.Task;
        }

        private sealed class IntegrityFailure : Exception
        {
            internal StandardIntegrityErrorCode Code { get; }
            internal IntegrityFailure(StandardIntegrityErrorCode code)
                : base($"Google Play integrity failed ({code}).") => Code = code;
        }
#endif
    }
}
