#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using Google;
using Google.Apis.AndroidPublisher.v3;
using Google.Apis.AndroidPublisher.v3.Data;
using Google.Apis.PlayIntegrity.v1;
using Google.Apis.PlayIntegrity.v1.Data;

namespace Golfie.Cloud
{
    public sealed class GooglePlayPolicy
    {
        public string PackageName { get; }
        public string CertificateSha256 { get; }
        public IReadOnlyCollection<long> VersionCodes { get; }
        public bool AcceptTestPurchases { get; }

        public GooglePlayPolicy(string packageName, string certificateSha256,
            IEnumerable<long> versionCodes, bool acceptTestPurchases)
        {
            if (packageName == null) throw new ArgumentNullException(nameof(packageName));
            if (certificateSha256 == null) throw new ArgumentNullException(nameof(certificateSha256));
            if (string.IsNullOrWhiteSpace(packageName))
                throw new ArgumentException("The Google Play package name is required.", nameof(packageName));
            if (string.IsNullOrWhiteSpace(certificateSha256))
                throw new ArgumentException("The app signing certificate is required.", nameof(certificateSha256));
            var certificate = certificateSha256.TrimEnd('=');
            if (!IsHash(certificate))
                throw new ArgumentException("The app signing certificate must be a base64url SHA-256 digest.", nameof(certificateSha256));
            var versions = new HashSet<long>(versionCodes ?? throw new ArgumentNullException(nameof(versionCodes)));
            if (versions.Count == 0 || versions.Any(version => version <= 0))
                throw new ArgumentException("Configure the allowed Android version codes.", nameof(versionCodes));

            PackageName = packageName;
            CertificateSha256 = certificate;
            VersionCodes = versions;
            AcceptTestPurchases = acceptTestPurchases;
        }

        internal static bool IsHash(string? value) =>
            value is { Length: 43 } && value.All(c => c is
                >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_');
    }

    /// <summary>
    /// Verifies Google-issued payment and integrity records. Cloud Code commits the grant afterwards.
    /// </summary>
    public sealed partial class GooglePlayVerification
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

        public async Task<ProductPurchaseV2?> VerifyPurchaseAsync(string accountId, string profileId,
            string uSku, string purchaseToken, bool includePending = false, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(accountId) || !Guid.TryParseExact(profileId, "N", out _) ||
                string.IsNullOrWhiteSpace(uSku) || !IsToken(purchaseToken))
                return null;

            var purchase = await ReadPurchaseAsync(purchaseToken, cancellationToken);
            bool accepted = AcceptsPurchase(purchase, accountId, profileId, uSku, _policy.AcceptTestPurchases) ||
                includePending && AcceptsPendingPurchase(purchase, accountId, profileId, uSku, _policy.AcceptTestPurchases);
            return accepted ? purchase : null;
        }

        public async Task<bool> VerifyIntegrityAsync(string requestHash, string token,
            CancellationToken cancellationToken = default)
        {
            if (!GooglePlayPolicy.IsHash(requestHash) || !IsToken(token)) return false;
            try
            {
                var verdict = await _integrity.V1.DecodeIntegrityToken(
                    new DecodeIntegrityTokenRequest { IntegrityToken = token }, _policy.PackageName)
                    .ExecuteAsync(cancellationToken);
                return AcceptsIntegrity(verdict.TokenPayloadExternal, requestHash, _policy,
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            }
            catch (GoogleApiException error) when (error.HttpStatusCode == HttpStatusCode.BadRequest)
            {
                return false;
            }
        }

        internal static bool AcceptsPurchase(ProductPurchaseV2? purchase, string accountId,
            string profileId, string uSku, bool acceptTestPurchases)
        {
            if (purchase?.PurchaseStateContext?.PurchaseState != "PURCHASED" ||
                purchase.PurchaseCompletionTimeDateTimeOffset == null ||
                !MatchesPurchase(purchase, accountId, profileId, uSku, acceptTestPurchases))
                return false;

            var offer = purchase.ProductLineItem[0].ProductOfferDetails;
            if (offer.RefundableQuantity != 1) return false;
            // Consumed records can only complete an already durable grant, never create a new one.
            return (purchase.AcknowledgementState, offer.ConsumptionState) is
                ("ACKNOWLEDGEMENT_STATE_PENDING", "CONSUMPTION_STATE_YET_TO_BE_CONSUMED") or
                ("ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED", "CONSUMPTION_STATE_YET_TO_BE_CONSUMED") or
                ("ACKNOWLEDGEMENT_STATE_ACKNOWLEDGED", "CONSUMPTION_STATE_CONSUMED");
        }

        internal static bool AcceptsPendingPurchase(ProductPurchaseV2? purchase, string accountId,
            string profileId, string uSku, bool acceptTestPurchases) =>
            purchase?.PurchaseStateContext?.PurchaseState == "PENDING" &&
            purchase.PurchaseCompletionTimeDateTimeOffset == null &&
            MatchesPurchase(purchase, accountId, profileId, uSku, acceptTestPurchases);

        private static bool MatchesPurchase(ProductPurchaseV2 purchase, string accountId,
            string profileId, string uSku, bool acceptTestPurchases) =>
            (purchase.TestPurchaseContext == null || acceptTestPurchases) &&
            purchase.ObfuscatedExternalAccountId == accountId && purchase.ObfuscatedExternalProfileId == profileId &&
            purchase.ProductLineItem is { Count: 1 } && purchase.ProductLineItem[0]?.ProductId == uSku &&
            purchase.ProductLineItem[0].ProductOfferDetails is { Quantity: 1, RentOfferDetails: null, PreorderOfferDetails: null };

        internal static bool AcceptsIntegrity(TokenPayloadExternal? payload, string requestHash,
            GooglePlayPolicy policy, long nowMilliseconds)
        {
            if (payload?.RequestDetails is not { } request || payload.AppIntegrity is not { } app)
                return false;

            return request.RequestPackageName == policy.PackageName && request.RequestHash == requestHash &&
                request.TimestampMillis >= nowMilliseconds - 120_000 &&
                request.TimestampMillis <= nowMilliseconds + 10_000 &&
                payload.TestingDetails?.IsTestingResponse != true &&
                app.PackageName == policy.PackageName && app.AppRecognitionVerdict == "PLAY_RECOGNIZED" &&
                app.VersionCode.HasValue && policy.VersionCodes.Contains(app.VersionCode.Value) &&
                app.CertificateSha256Digest is { Count: 1 } &&
                app.CertificateSha256Digest[0]?.TrimEnd('=') == policy.CertificateSha256 &&
                payload.AccountDetails?.AppLicensingVerdict == "LICENSED" &&
                payload.DeviceIntegrity?.DeviceRecognitionVerdict?.Contains("MEETS_DEVICE_INTEGRITY") == true;
        }

        private static bool IsToken(string? token) => token is { Length: > 0 and <= 16_384 } &&
            token.All(c => c is >= '!' and <= '~');
    }
}
