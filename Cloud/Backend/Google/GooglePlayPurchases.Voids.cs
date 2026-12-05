using System.Globalization;
using System.Net.Http.Json;

namespace Golfie.Economy;

public sealed partial class GooglePlayPurchases
{
    private sealed record VoidedPurchase(string PurchaseToken, string VoidedTimeMillis);
    private sealed record Pagination(string? NextPageToken);
    private sealed record VoidedPage(VoidedPurchase[]? VoidedPurchases, Pagination? TokenPagination);

    internal async Task<Dictionary<string, DateTimeOffset>> ReadVoidsAsync(CancellationToken cancellationToken)
    {
        // Google defaults to orders it saw voided within 30 days. The actual void time may be older.
        const int pageSize = 50;
        string endpoint = _endpoint + $"voidedpurchases?type=0&maxResults={pageSize}";
        string url = endpoint;
        var times = new Dictionary<string, DateTimeOffset>();
        var seen = new HashSet<string>();
        for (int page = 0; page < 30; page++)
        {
            var result = await _google.GetFromJsonAsync<VoidedPage>(url, PayloadOptions, cancellationToken);
            if (result == null || result.VoidedPurchases?.Length > pageSize)
                throw new InvalidDataException("Invalid voided purchase page.");

            foreach (var row in result.VoidedPurchases ?? [])
            {
                if (string.IsNullOrWhiteSpace(row?.PurchaseToken) || row.PurchaseToken.Length > 4096 ||
                    !long.TryParse(row.VoidedTimeMillis, NumberStyles.None, CultureInfo.InvariantCulture, out long millis))
                    throw new InvalidDataException("Invalid voided purchase.");
                string hash = VerifiedPurchase.KeyFor(Provider, ProofHash.Fingerprint(row.PurchaseToken));
                var time = DateTimeOffset.FromUnixTimeMilliseconds(millis);
                if (time > times.GetValueOrDefault(hash))
                    times[hash] = time;
            }

            string? next = result.TokenPagination?.NextPageToken;
            if (string.IsNullOrEmpty(next))
                return times;
            if (next.Length > 4096 || !seen.Add(next))
                throw new InvalidDataException("Invalid voided purchase pagination.");
            url = endpoint + "&token=" + Uri.EscapeDataString(next);
        }
        throw new InvalidDataException("Voided purchase report exceeded 30 pages.");
    }
}
