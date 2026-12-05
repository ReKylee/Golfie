#nullable enable
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Golfie.Economy;

public sealed class PlayIntegrityVerifier : IEconomyVerifier
{
    private readonly HttpClient _google;
    private readonly string _package;
    private readonly Uri _endpoint;
    private readonly string _certificate;
    private readonly HashSet<long> _versions;
    private readonly CancellationToken _cancellationToken;

    private static readonly JsonSerializerOptions VerdictOptions = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        PropertyNameCaseInsensitive = false
    };

    // The host supplies a server-authenticated client with redirects disabled.
    public PlayIntegrityVerifier(HttpClient google, string package, byte[] certificateSha256,
        IEnumerable<long> versionCodes, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(package);
        if (certificateSha256 is not { Length: 32 })
            throw new ArgumentException("Expected the Play app signing certificate SHA-256.", nameof(certificateSha256));

        _google = google ?? throw new ArgumentNullException(nameof(google));
        _package = package;
        _endpoint = new Uri($"https://playintegrity.googleapis.com/v1/{Uri.EscapeDataString(package)}:decodeIntegrityToken");
        _certificate = ProofHash.Encode(certificateSha256);
        _versions = new HashSet<long>(versionCodes);
        _cancellationToken = cancellationToken;
    }

    public async ValueTask<bool> VerifyAsync(string requestHash, string proof)
    {
        if (requestHash?.Length != 43 || !Proof.Valid(proof))
            return false;

        using var response = await _google.PostAsJsonAsync(_endpoint, new { integrityToken = proof }, _cancellationToken);
        if (response.StatusCode == HttpStatusCode.BadRequest)
            return false;
        response.EnsureSuccessStatusCode();

        try
        {
            var result = await response.Content.ReadFromJsonAsync<DecodeResult>(VerdictOptions, _cancellationToken);
            return Accepted(result?.TokenPayloadExternal, requestHash);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private bool Accepted(Payload? payload, string hash)
    {
        if (payload?.RequestDetails is not { } request || payload.AppIntegrity is not { } app)
            return false;

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return request.RequestPackageName == _package && request.RequestHash == hash
            && request.TimestampMillis >= now - 120_000 && request.TimestampMillis <= now + 10_000
            && payload.TestingDetails?.IsTestingResponse != true
            && app.PackageName == _package && app.AppRecognitionVerdict == "PLAY_RECOGNIZED"
            && app.VersionCode > 0 && _versions.Contains(app.VersionCode)
            && app.CertificateSha256Digest is [var certificate]
            && (certificate == _certificate || certificate == _certificate + "=")
            && payload.AccountDetails?.AppLicensingVerdict == "LICENSED"
            && payload.DeviceIntegrity?.DeviceRecognitionVerdict is { } labels
            && Array.IndexOf(labels, "MEETS_DEVICE_INTEGRITY") >= 0;
    }

    private sealed record DecodeResult(Payload? TokenPayloadExternal);
    private sealed record Payload(Request? RequestDetails, App? AppIntegrity, Account? AccountDetails,
        Device? DeviceIntegrity, Testing? TestingDetails);
    private sealed record Request(string RequestPackageName, string RequestHash, long TimestampMillis);
    private sealed record App(string PackageName, string AppRecognitionVerdict, long VersionCode, string[] CertificateSha256Digest);
    private sealed record Account(string AppLicensingVerdict);
    private sealed record Device(string[] DeviceRecognitionVerdict);
    private sealed record Testing(bool IsTestingResponse);
}
