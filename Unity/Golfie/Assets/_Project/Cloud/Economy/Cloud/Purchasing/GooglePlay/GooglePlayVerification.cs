#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using Google;
using Google.Apis.AndroidPublisher.v3;
using Google.Apis.PlayIntegrity.v1;
using Google.Apis.PlayIntegrity.v1.Data;
using Google.Apis.Requests;
using Google.Apis.Auth.OAuth2.Responses;
using System.Net.Http;

namespace Golfie.Cloud
{
    /// <summary>
    /// Verifies Google-issued payment and integrity records. Cloud Code commits the grant afterwards.
    /// </summary>
    public sealed partial class GooglePlayVerification : IDisposable
    {
        private readonly AndroidPublisherService _publisher;
        private readonly PlayIntegrityService _integrity;
        private readonly GooglePlayPolicy _policy;

        public GooglePlayVerification(AndroidPublisherService publisher, PlayIntegrityService integrity,
            GooglePlayPolicy policy)
        {
            _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));
            _integrity = integrity ?? throw new ArgumentNullException(nameof(integrity));
            _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        }

        internal async Task<bool> VerifyIntegrityAsync(string requestHash, string token)
        {
            var request = _integrity.V1.DecodeIntegrityToken(
                new DecodeIntegrityTokenRequest { IntegrityToken = token }, _policy.PackageName);
            var result = await ExecuteAsync(request);
            return _policy.AcceptsIntegrity(result?.TokenPayloadExternal, requestHash,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        // Google embeds purchase tokens in request URLs. A transport exception must never reach the player or logs.
        private static async Task<T?> ExecuteAsync<T>(IClientServiceRequest<T> request) where T : class
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                return await request.ExecuteAsync(timeout.Token);
            }
            catch (GoogleApiException error) when (error.HttpStatusCode is
                HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                return null;
            }
            catch (Exception error) when (error is GoogleApiException or HttpRequestException or
                OperationCanceledException or TokenResponseException)
            {
                throw new InvalidOperationException("Google Play verification is unavailable. Retry the original order.");
            }
        }

        internal static bool IsToken(string? token) => token is { Length: > 0 and <= 16_384 } &&
            token.All(c => c is >= '!' and <= '~');

        public void Dispose()
        {
            _publisher.Dispose();
            _integrity.Dispose();
        }
    }
}
