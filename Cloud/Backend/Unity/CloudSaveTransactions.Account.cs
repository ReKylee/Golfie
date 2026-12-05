#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Golfie.Economy;

namespace Golfie.Save;

public sealed record ConfirmedSnapshot(EconomyReceipt Receipt, IReadOnlyDictionary<string, int> Values);

public sealed class AccountNotOpenException() : Exception("Open the account before submitting commands.");

public sealed partial class CloudSaveTransactions
{
    public async Task<ConfirmedSnapshot> OpenAccountAsync(IAccountClaims claims)
    {
        var snapshot = await ReadSnapshotAsync();
        if (snapshot != null)
            return snapshot;
        if (!await claims.TryClaimProvisioningAsync(PlayerId, _cancellationToken))
            throw new IOException("Account initialization is pending or requires reconciliation.");

        // Unity has no conditional create. Never retry this POST, even on a timeout.
        // After the durable claim, allow it to finish if the caller disconnects.
        using var response = await _http.PostAsJsonAsync(_endpoint + "items",
            new { key = SaveKeys.LastReceipt.Name, value = default(EconomyReceipt) }, JsonSerializerOptions.Default);
        response.EnsureSuccessStatusCode();
        return new ConfirmedSnapshot(default, new Dictionary<string, int>());
    }

    /// <summary>
    /// Reads stored progress, including retired items. Missing values retain their SaveKeys defaults.
    /// A null result means the entire protected access class is empty.
    /// </summary>
    public async Task<ConfirmedSnapshot?> ReadSnapshotAsync()
    {
        Task<JsonElement> Page(string? after = null) =>
            _http.GetFromJsonAsync<JsonElement>(_endpoint + "items" +
                (after == null ? "" : "?after=" + Identifier(after)), _cancellationToken);

        var page = await Page();
        var rows = page.GetProperty("results");
        if (rows.GetArrayLength() == 0 && !HasMore(page))
            return null;

        // A small account needs one GET. For larger accounts the receipt must
        // bracket the scan, even when its key sorts after the first page.
        Head? before = null;
        if (HasMore(page) && !rows.EnumerateArray().Any(row =>
                row.GetProperty("key").GetString() == SaveKeys.LastReceipt.Name))
        {
            await ReadAsync([]);
            before = _loaded;
            page = await Page();
        }

        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        Head? head = null;
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        // Cloud Save limits each access class to 2,000 items, paged in groups of 20.
        for (int pageNumber = 1; ; pageNumber++)
        {
            rows = page.GetProperty("results");
            if (rows.GetArrayLength() > BatchLimit)
                throw new InvalidDataException("Oversized Cloud Save page.");
            string? lastKey = null;
            bool includesHead = false;
            foreach (var row in rows.EnumerateArray())
            {
                lastKey = Identifier(row.GetProperty("key").GetString());
                if (lastKey == SaveKeys.LastReceipt.Name)
                {
                    if (head != null)
                        throw new InvalidDataException("Duplicate protected receipt.");
                    head = ReadHead(row);
                    includesHead = true;
                    if (before != null && before != head)
                        throw new IOException("Revision changed during account refresh.");
                }
                else if (lastKey.StartsWith(SaveKeys.Prefix, StringComparison.Ordinal) &&
                         !values.TryAdd(lastKey, row.GetProperty("value").GetInt32()))
                    throw new InvalidDataException("Duplicate protected progress key.");
            }

            if (!HasMore(page))
            {
                if (head == null)
                    throw new InvalidDataException("Protected data exists without a receipt.");
                if (!includesHead)
                {
                    await ReadAsync([]);
                    if (head != _loaded)
                        throw new IOException("Revision changed during account refresh.");
                }
                return new ConfirmedSnapshot(head.Receipt, values);
            }
            if (pageNumber == 100)
                throw new InvalidDataException("Too many Cloud Save pages.");
            // Never forward service credentials to a URL supplied in links.next.
            if (lastKey == null || !cursors.Add(lastKey))
                throw new InvalidDataException("Invalid Cloud Save cursor.");
            page = await Page(lastKey);
        }
    }
}
