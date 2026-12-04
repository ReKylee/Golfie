using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Golfie.Courses;
using Golfie.Economy;
using EconomyDefinition = Golfie.Economy.Economy;
using static Golfie.Save.SaveKeys;

namespace Golfie.Save;

// Construct per invocation with the server identity and an environment-scoped service bearer token.
public sealed class CloudSaveTransactions : ITransactionSaveService
{
    private readonly HttpClient _http;
    private readonly string _endpoint;
    private sealed record Head(EconomyReceipt Receipt, string WriteLock);
    private Head _loaded;
    private readonly Dictionary<ProgressKey<int>, int> _values = new();

    public string PlayerId { get; }

    public CloudSaveTransactions(HttpClient http, string projectId, string environmentId, string playerId)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        PlayerId = $"{Identifier(projectId)}/{Identifier(environmentId)}/{Identifier(playerId)}";
        _endpoint = $"https://cloud-save.services.api.unity.com/v1/data/projects/{projectId}/players/{playerId}/protected/";
    }

    private static string Identifier(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 255 ||
            value.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_'))
            throw new ArgumentException("Invalid Cloud Save identifier.");
        return value;
    }

    private static Head ReadHead(JsonElement row)
    {
        if (!row.TryGetProperty("writeLock", out var token) || string.IsNullOrWhiteSpace(token.GetString()))
            throw new InvalidDataException("Missing economy revision write lock.");
        var value = row.GetProperty("value");
        var receipt = value.Deserialize<EconomyReceipt>();
        if (!value.TryGetProperty(nameof(EconomyReceipt.Revision), out _) ||
            !(receipt.Equals(default(EconomyReceipt)) || IsApplied(receipt)))
            throw new InvalidDataException("Invalid protected receipt.");
        return new Head(receipt, token.GetString());
    }

    public T Load<T>(SaveKey<T> key) where T : notnull
    {
        if (_loaded == null)
            throw new InvalidOperationException("Prepare the protected transaction before reading.");
        if (key is ProgressKey<int> progress)
            return (T)(object)_values[progress];
        if (LastReceipt.Equals(key))
            return (T)(object)_loaded.Receipt;
        throw new ArgumentException("Expected a progress key.", nameof(key));
    }

    public async ValueTask PrepareAsync(EconomyRequest? request, EconomyDefinition rules, CourseCatalog courses)
    {
        if (request is not EconomyRequest command)
        {
            await ReadAsync([]);
            return;
        }

        // Only a win depends on a course ID stored in the protected attempt.
        Head before = null;
        if (command.Action == EconomyAction.Win)
        {
            await ReadAsync([]);
            var receipt = _loaded.Receipt;
            if (receipt.Revision != command.ExpectedRevision || receipt.Attempt.Id == Guid.Empty ||
                receipt.Attempt.Id != command.AttemptId || receipt.Attempt.RulesVersion != rules.Version ||
                courses.Find(receipt.Attempt.CourseId) == null)
                return;
            before = _loaded;
        }

        ProgressKey<int>[] keys = command.Action switch
        {
            EconomyAction.Begin when courses.Find(command.CourseId) is { Previous: not null } course =>
                [SaveKeys.Course(course.Id).BestStars, SaveKeys.Course(course.Previous.Id).BestStars],
            EconomyAction.Win => [SaveKeys.Course(before.Receipt.Attempt.CourseId).BestStars, Stickers, Experience, Coins, Diamonds],
            EconomyAction.Continue => [Diamonds],
            EconomyAction.Undo => [Coins, FreeUndosUsed, LastFreeUndoWeek],
            EconomyAction.HoleMagnet => [Coins, FreeMagnetsUsed, LastFreeMagnetWeek],
            EconomyAction.DailyGift => [DailyRewardLastDay, GiftDay, Coins, Diamonds],
            EconomyAction.Upgrade => [SaveKeys.ClubTier, Coins],
            EconomyAction.Buy when rules.Shop.FindOffer(command.PurchaseId) is ShopOffer offer =>
                [Balance(offer.Cost.Type), offer.IsCoinBundle ? Coins : OwnsSkin(offer.ResourceId)],
            _ => []
        };

        await ReadAsync(keys, before);
    }

    private async ValueTask ReadAsync(ProgressKey<int>[] keys, Head before = null)
    {
        _loaded = null;
        _values.Clear();
        var requested = keys.ToDictionary(k => k.Name, StringComparer.Ordinal);
        string query = "items?keys=" + LastReceipt.Name + string.Concat(keys.Select(k => "&keys=" + Identifier(k.Name)));
        var page = await _http.GetFromJsonAsync<JsonElement>(_endpoint + query);
        if (page.TryGetProperty("links", out var links) && links.ValueKind != JsonValueKind.Null &&
            links.TryGetProperty("next", out var next) && !string.IsNullOrEmpty(next.GetString()))
            throw new InvalidDataException("Transaction keys must fit on one page.");

        Head head = null;
        foreach (var row in page.GetProperty("results").EnumerateArray())
        {
            string key = row.GetProperty("key").GetString();
            if (key == LastReceipt.Name && head == null)
                head = ReadHead(row);
            else
            {
                if (key == null || !requested.Remove(key, out var progress))
                    throw new InvalidDataException("Unexpected protected transaction key.");
                _values.Add(progress, row.GetProperty("value").GetInt32());
            }
        }

        if (head == null)
            throw new InvalidDataException("Protected economy receipt is missing. Provision this account before use.");
        if (before != null && before != head)
        {
            if (head.Receipt.Revision <= before.Receipt.Revision)
                throw new InvalidOperationException("Receipt changed without advancing the economy revision.");
            // The course keys came from the old attempt. Only the new receipt can resolve this retry.
            _values.Clear();
            _loaded = head;
            return;
        }
        // A missing requested key uses its default. An unrequested read fails.
        foreach (var key in requested.Values)
            _values.Add(key, key.DefaultValue);
        _loaded = head;
    }

    private static bool IsApplied(EconomyReceipt receipt) =>
        receipt.Revision > 0 && receipt.Status == EconomyStatus.Applied &&
        receipt.RequestId != Guid.Empty && !string.IsNullOrEmpty(receipt.RequestHash);

    public async ValueTask<bool> TryCommitAsync(long expectedRevision, EconomyReceipt receipt,
        IReadOnlyDictionary<ProgressKey<int>, int> changes)
    {
        var head = _loaded ?? throw new InvalidOperationException("Load the protected receipt before committing.");
        if (head.Receipt.Revision != expectedRevision)
            return false;
        if (!IsApplied(receipt) || receipt.Revision != checked(expectedRevision + 1))
            throw new ArgumentException("Expected an applied receipt for the next revision.", nameof(receipt));
        if (changes.Count > 19)
            throw new ArgumentException("Changes and receipt must fit in one protected batch.", nameof(changes));

        var data = new List<object>(changes.Count + 1)
        {
            new { key = LastReceipt.Name, value = receipt, writeLock = head.WriteLock }
        };
        foreach (var change in changes)
            if (_values[change.Key] != change.Value)
                data.Add(new { key = change.Key.Name, value = change.Value });

        // Keep property casing stable inside the receipt across reads and writes.
        using var response = await _http.PostAsJsonAsync(_endpoint + "item-batch", new { data },
            JsonSerializerOptions.Default);
        if (response.StatusCode == HttpStatusCode.Conflict)
            return false;
        response.EnsureSuccessStatusCode();
        return true;
    }
}
