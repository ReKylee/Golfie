#nullable enable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

namespace Golfie.Economy;

public interface IGameplayVerifier
{
    /// <summary>
    /// Resolve evidence by hash and validate the requested outcome against the player's
    /// attempt and rules. Return the verified evidence's SHA-256 digest, or null on failure.
    /// </summary>
    ValueTask<byte[]?> VerifyAsync(string playerId, EconomyRequest request, AttemptState attempt);
}

public sealed class PlayIntegrityVerifier : IEconomyVerifier
{
    private readonly HttpClient _google;
    private readonly string _package;
    private readonly Uri _endpoint;
    private readonly string _certificate;
    private readonly HashSet<long> _versions;
    private readonly IGameplayVerifier? _gameplay;

    // The host supplies a server-authenticated client with redirects disabled.
    public PlayIntegrityVerifier(HttpClient google, string package, byte[] certificateSha256,
        IEnumerable<long> versionCodes, IGameplayVerifier? gameplay = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(package);
        if (certificateSha256 is not { Length: 32 })
            throw new ArgumentException("Expected the Play app signing certificate SHA-256.", nameof(certificateSha256));

        _google = google ?? throw new ArgumentNullException(nameof(google));
        _package = package;
        _endpoint = new Uri($"https://playintegrity.googleapis.com/v1/{Uri.EscapeDataString(package)}:decodeIntegrityToken");
        _certificate = Encode(certificateSha256);
        _versions = new HashSet<long>(versionCodes);
        _gameplay = gameplay;
    }

    public async ValueTask<bool> VerifyAsync(string playerId, EconomyRequest request, string requestHash,
        AttemptState attempt, string proof)
    {
        if (!request.Valid || string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(proof) ||
            proof.Length > 65536 || requestHash != request.Hash(playerId))
            return false;

        bool needsEvidence = request.Action switch
        {
            EconomyAction.Win or EconomyAction.Continue or EconomyAction.Undo or EconomyAction.HoleMagnet => true,
            EconomyAction.Begin or EconomyAction.Abandon or EconomyAction.Buy or
                EconomyAction.Upgrade or EconomyAction.DailyGift => false,
            _ => throw new ArgumentOutOfRangeException(nameof(request))
        };
        if (needsEvidence && (_gameplay == null || request.EvidenceHash?.Length != 43))
            return false;

        using var response = await _google.PostAsJsonAsync(_endpoint, new { integrityToken = proof });
        if (!response.IsSuccessStatusCode)
            return false;

        try
        {
            var result = await response.Content.ReadFromJsonAsync<DecodeResult>();
            if (!Accepted(result?.TokenPayloadExternal, requestHash))
                return false;
        }
        catch (JsonException)
        {
            return false;
        }

        if (!needsEvidence)
            return true;
        byte[]? digest = await _gameplay!.VerifyAsync(playerId, request, attempt);
        return digest is { Length: 32 } && Encode(digest) == request.EvidenceHash;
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

    private static string Encode(byte[] digest) =>
        Convert.ToBase64String(digest).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed record DecodeResult(Payload? TokenPayloadExternal);
    private sealed record Payload(Request? RequestDetails, App? AppIntegrity, Account? AccountDetails,
        Device? DeviceIntegrity, Testing? TestingDetails);
    private sealed record Request(string RequestPackageName, string RequestHash, long TimestampMillis);
    private sealed record App(string PackageName, string AppRecognitionVerdict, long VersionCode, string[] CertificateSha256Digest);
    private sealed record Account(string AppLicensingVerdict);
    private sealed record Device(string[] DeviceRecognitionVerdict);
    private sealed record Testing(bool IsTestingResponse);
}
