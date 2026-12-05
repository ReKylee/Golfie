#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Courses;
using Golfie.Economy;
using EconomyDefinition = Golfie.Economy.Economy;
using static Golfie.Economy.IPurchaseStore;
using static Golfie.Save.SaveKeys;

namespace Golfie.Save;

// Construct per invocation with the server identity and an environment-scoped service bearer token.
public sealed partial class CloudSaveTransactions : ITransactionStore, IPurchaseStore
{
    internal const int BatchLimit = 20;
    private readonly HttpClient _http;
    private readonly string _endpoint;
    private readonly CancellationToken _cancellationToken;
    private sealed record Head(EconomyReceipt Receipt, string? WriteLock);
    private Head? _loaded;
    private readonly Dictionary<ProgressKey<int>, int> _values = new();

    public string PlayerId { get; }

    /// <summary>
    /// Absolute values written by this invocation, or null when nothing was committed.
    /// </summary>
    public IReadOnlyDictionary<string, int>? CommittedValues { get; private set; }

    public CloudSaveTransactions(HttpClient http, string projectId, string environmentId, string playerId,
        CancellationToken cancellationToken = default)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _cancellationToken = cancellationToken;
        PlayerId = $"{Identifier(projectId)}/{Identifier(environmentId)}/{Identifier(playerId)}";
        _endpoint = $"https://cloud-save.services.api.unity.com/v1/data/projects/{projectId}/players/{playerId}/protected/";
    }

    private static string Identifier(string? value)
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

        ProgressKey<int>[] keys = command.Action switch
        {
            EconomyAction.Begin when courses.Find(command.CourseId) is { Previous: not null } course =>
                [SaveKeys.BestStars(course.Id), SaveKeys.BestStars(course.Previous.Id)],
            // The supplied ID selects keys. The authority checks it against the locked attempt.
            EconomyAction.Win or EconomyAction.OfflineWin when courses.Find(command.CourseId) is { } won =>
                [SaveKeys.BestStars(won.Id), FirstWinTime(won.Id), Stickers, Experience, Coins, Diamonds,
                    .. command.Action == EconomyAction.OfflineWin && won.Previous != null
                        ? new[] { SaveKeys.BestStars(won.Previous.Id) } : Array.Empty<ProgressKey<int>>()],
            EconomyAction.Continue => [Diamonds],
            EconomyAction.Undo or EconomyAction.HoleMagnet => BoosterKeys(rules.BoosterFor(command.Action)),
            EconomyAction.DailyGift => [DailyRewardLastDay, GiftDay, Coins, Diamonds],
            EconomyAction.Upgrade => [SaveKeys.ClubTier, Coins],
            EconomyAction.Buy when rules.Shop.TryFind<WalletOffer>(command.CatalogListingId, command.USku, out var catalog, out var offer) =>
                CheckoutKeys(catalog, offer).Distinct().ToArray(),
            _ => []
        };

        await ReadAsync(keys);
    }

    private static ProgressKey<int>[] BoosterKeys(Booster booster)
    {
        var (used, week) = FreeUses(booster);
        return [Coins, used, week];
    }

    public async Task<bool> PreflightAsync(EconomyDefinition rules, string catalogListingId, string uSku)
    {
        if (!rules.Shop.TryFind<IapOffer>(catalogListingId, uSku, out var catalog, out var offer))
            return false;

        await ReadAsync(CheckoutKeys(catalog, offer).Distinct().ToArray());
        return rules.Shop.CanPurchase<IapOffer>(catalogListingId, uSku, this, DateTimeOffset.UtcNow);
    }

    internal static void Validate(EconomyDefinition economy)
    {
        foreach (var catalog in economy.Shop.Catalogs)
        {
            foreach (var offer in catalog.Offers)
            {
                // Each checkout reads the receipt. Paid orders also persist a recovery marker.
                if (CheckoutKeys(catalog, offer).Distinct().Count() + 1 > BatchLimit ||
                    offer is IapOffer && offer.Item.Grants.Count() + 2 > BatchLimit)
                    throw new InvalidDataException($"Listing '{offer.CatalogListingId}' exceeds the Cloud Save batch limit.");
            }
        }
    }

    private static IEnumerable<ProgressKey<int>> CheckoutKeys(ShopCatalog catalog, ShopOffer offer)
    {
        if (catalog.Window.FirstWinCourseId > 0)
            yield return FirstWinTime(catalog.Window.FirstWinCourseId);
        if (offer.Window.FirstWinCourseId > 0)
            yield return FirstWinTime(offer.Window.FirstWinCourseId);
        if (offer is WalletOffer wallet)
            foreach (var cost in wallet.Prices)
                yield return Balance(cost.Type);
        foreach (var grant in offer.Item.Grants)
            yield return grant.Key;
    }

    Task<string?> IPurchaseStore.PreparePurchaseAsync(ShopItem item) =>
        ReadAsync([..item.Grants.Select(grant => grant.Key)], purchase: true);

    private static bool HasMore(JsonElement page) =>
        page.TryGetProperty("links", out var links) && links.ValueKind != JsonValueKind.Null &&
        links.TryGetProperty("next", out var next) && !string.IsNullOrEmpty(next.GetString());

    private async Task<string?> ReadAsync(ProgressKey<int>[] keys, bool purchase = false)
    {
        _loaded = null;
        CommittedValues = null;
        _values.Clear();
        var requested = keys.ToDictionary(k => k.Name, StringComparer.Ordinal);
        string query = "items?keys=" + LastReceipt.Name + string.Concat(keys.Select(k => "&keys=" + Identifier(k.Name)));
        if (purchase)
            query += "&keys=" + LastPurchase;
        var page = await _http.GetFromJsonAsync<JsonElement>(_endpoint + query, _cancellationToken);
        if (HasMore(page))
            throw new InvalidDataException("Transaction keys must fit on one page.");

        Head? head = null;
        string? orderHash = null;
        foreach (var row in page.GetProperty("results").EnumerateArray())
        {
            string? key = row.GetProperty("key").GetString();
            if (key == LastReceipt.Name && head == null)
                head = ReadHead(row);
            else if (purchase && key == LastPurchase && orderHash == null)
            {
                if (!row.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.String ||
                    !ValidOrderHash(value.GetString()))
                    throw new InvalidDataException("Invalid protected purchase marker.");
                orderHash = value.GetString();
            }
            else
            {
                if (key == null || !requested.Remove(key, out var progress))
                    throw new InvalidDataException("Unexpected protected transaction key.");
                _values.Add(progress, row.GetProperty("value").GetInt32());
            }
        }

        if (head == null)
            throw new AccountNotOpenException();
        if (purchase && head.Receipt.Action == EconomyAction.Redeem && head.Receipt.RequestHash != orderHash)
            throw new InvalidDataException("Protected purchase marker does not match the latest receipt.");
        // A missing requested key uses its default. An unrequested read fails.
        foreach (var key in requested.Values)
            _values.Add(key, key.DefaultValue);
        _loaded = head;
        return orderHash;
    }

    private static bool IsApplied(EconomyReceipt receipt) =>
        receipt.Revision > 0 && receipt.Status == EconomyStatus.Applied &&
        receipt.RequestId != Guid.Empty && !string.IsNullOrEmpty(receipt.RequestHash);

    public ValueTask<bool> TryCommitAsync(long expectedRevision, EconomyReceipt receipt,
        IReadOnlyDictionary<ProgressKey<int>, int> changes)
    {
        if (receipt.Action == EconomyAction.Redeem)
            throw new ArgumentException("Store purchases require an order marker.", nameof(receipt));
        return CommitAsync(expectedRevision, receipt, changes, null);
    }

    ValueTask<bool> IPurchaseStore.CommitPurchaseAsync(EconomyReceipt receipt,
        IReadOnlyDictionary<ProgressKey<int>, int> changes, string orderHash)
    {
        if (receipt.Action != EconomyAction.Redeem || receipt.RequestHash != orderHash || !ValidOrderHash(orderHash))
            throw new ArgumentException("Expected a purchase receipt with the verified order hash.", nameof(receipt));
        return CommitAsync(checked(receipt.Revision - 1), receipt, changes, orderHash);
    }

    private async ValueTask<bool> CommitAsync(long expectedRevision, EconomyReceipt receipt,
        IReadOnlyDictionary<ProgressKey<int>, int> changes, string? orderHash)
    {
        var head = _loaded ?? throw new InvalidOperationException("Load the protected receipt before committing.");
        if (head.Receipt.Revision != expectedRevision || head.WriteLock == null)
            return false;
        if (!IsApplied(receipt) || receipt.Revision != checked(expectedRevision + 1))
            throw new ArgumentException("Expected an applied receipt for the next revision.", nameof(receipt));

        var data = new List<object>(changes.Count + 1)
        {
            new { key = LastReceipt.Name, value = receipt, writeLock = head.WriteLock }
        };
        var values = new Dictionary<string, int>(changes.Count, StringComparer.Ordinal);
        foreach (var (key, value) in changes)
        {
            if (_values[key] == value) continue;
            values.Add(key.Name, value);
            data.Add(new { key = key.Name, value });
        }

        if (orderHash != null)
            data.Add(new { key = LastPurchase, value = orderHash });
        if (data.Count > BatchLimit)
            throw new ArgumentException("Changes must fit in one protected batch.", nameof(changes));

        // Keep property casing stable inside the receipt across reads and writes.
        using var response = await _http.PostAsJsonAsync(_endpoint + "item-batch", new { data },
            JsonSerializerOptions.Default, _cancellationToken);
        if (response.StatusCode == HttpStatusCode.Conflict)
            return false;
        response.EnsureSuccessStatusCode();

        // The consumed lock cannot authorize a second commit. Return confirmed
        // values from the batch so the client needn't re-download its account.
        _loaded = new Head(receipt, null);
        foreach (var (key, value) in changes)
            _values[key] = value;
        CommittedValues = values;
        return true;
    }
}
