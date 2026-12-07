using System;
using System.Threading.Tasks;
#if UNITY_ANDROID && !UNITY_EDITOR
using Google.Play.Common;
using Google.Play.Integrity;
#endif

namespace Golfie.Purchasing
{
    /// <summary>
    /// A shared, warmed Google provider. Every protected request receives its own bound token.
    /// </summary>
    public sealed class PlayIntegrity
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
            if (string.IsNullOrEmpty(requestHash) || requestHash.Length != 43)
                throw new ArgumentException("A SHA-256 request fingerprint is required.", nameof(requestHash));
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
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var preparing = _preparing ??= Await(_manager.PrepareIntegrityToken(new PrepareIntegrityTokenRequest(_projectNumber)));
                try
                {
                    var provider = await preparing;
                    var token = await Await(provider.Request(new StandardIntegrityTokenRequest(requestHash)));
                    if (string.IsNullOrWhiteSpace(token.Token))
                        throw new InvalidOperationException("Google Play returned no integrity token.");
                    return token.Token;
                }
                catch (IntegrityFailure error) when (attempt == 0 &&
                    error.Code == StandardIntegrityErrorCode.IntegrityTokenProviderInvalid)
                {
                    if (ReferenceEquals(_preparing, preparing)) _preparing = null;
                }
                catch
                {
                    if (ReferenceEquals(_preparing, preparing) && (preparing.IsFaulted || preparing.IsCanceled))
                        _preparing = null;
                    throw;
                }
            }
            throw new InvalidOperationException("The Google Play integrity provider could not be refreshed.");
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
            var finished = await Task.WhenAny(completion.Task, Task.Delay(TimeSpan.FromSeconds(60)));
            if (finished != completion.Task) throw new TimeoutException("Google Play integrity timed out.");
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
