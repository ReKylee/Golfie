#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Google.Apis.PlayIntegrity.v1.Data;

namespace Golfie.Cloud
{
    public sealed class GooglePlayPolicy
    {
        public string PackageName { get; }
        public string CertificateSha256 { get; }
        private readonly HashSet<long> _versions;
        public bool AcceptTestPurchases { get; }

        public GooglePlayPolicy(string packageName, string certificateSha256,
            IEnumerable<long> versionCodes, bool acceptTestPurchases)
        {
            if (string.IsNullOrWhiteSpace(packageName))
                throw new ArgumentException("The Google Play package name is required.", nameof(packageName));
            if (string.IsNullOrWhiteSpace(certificateSha256))
                throw new ArgumentException("The app signing certificate is required.", nameof(certificateSha256));
            var certificate = certificateSha256.TrimEnd('=');
            if (!IsHash(certificate))
                throw new ArgumentException("The app signing certificate must be a base64url SHA-256 digest.", nameof(certificateSha256));
            _versions = new HashSet<long>();
            foreach (long code in versionCodes ?? throw new ArgumentNullException(nameof(versionCodes)))
            {
                if (code <= 0) throw new ArgumentOutOfRangeException(nameof(versionCodes));
                _versions.Add(code);
            }
            if (_versions.Count == 0)
                throw new ArgumentException("Configure the allowed Android version codes.", nameof(versionCodes));

            PackageName = packageName;
            CertificateSha256 = certificate;
            AcceptTestPurchases = acceptTestPurchases;
        }

        internal bool AcceptsIntegrity(TokenPayloadExternal? payload, string requestHash, long nowMilliseconds)
        {
            if (payload?.RequestDetails is not { } request || payload.AppIntegrity is not { } app)
                return false;

            return request.RequestPackageName == PackageName && request.RequestHash == requestHash &&
                request.TimestampMillis >= nowMilliseconds - 120_000 &&
                request.TimestampMillis <= nowMilliseconds + 10_000 &&
                payload.TestingDetails?.IsTestingResponse != true &&
                app.PackageName == PackageName && app.AppRecognitionVerdict == "PLAY_RECOGNIZED" &&
                app.VersionCode.HasValue && _versions.Contains(app.VersionCode.Value) &&
                app.CertificateSha256Digest is { Count: 1 } &&
                app.CertificateSha256Digest[0]?.TrimEnd('=') == CertificateSha256 &&
                payload.AccountDetails?.AppLicensingVerdict == "LICENSED" &&
                payload.DeviceIntegrity?.DeviceRecognitionVerdict?.Contains("MEETS_DEVICE_INTEGRITY") == true;
        }

        private static bool IsHash(string? value) =>
            value is { Length: 43 } && value.All(c => c is
                >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_');
    }
}
