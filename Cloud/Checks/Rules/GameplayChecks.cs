using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Courses;
using Golfie.Economy;
using Golfie.Save;
using static Golfie.Economy.EconomyAction;

internal static class GameplayChecks
{
    public static async Task RunAsync(Economy rules, CourseCatalog courses)
    {
        var account = new Account();
        using var http = new HttpClient(account);
        var app = new Integrity();
        var course = courses.Find(102);
        int afterOne = course.MoveLimit - 1;

        async Task<EconomyReceipt> Send(EconomyAction action, EconomyStatus status = EconomyStatus.Applied,
            int left = 0, int coins = 0, int stickers = 0, int? version = null, string proofPlayer = null,
            Guid? ticket = null, int? id = null)
        {
            var save = new CloudSaveTransactions(http, "project", "environment", "player");
            var before = account.Receipt;
            var request = new EconomyRequest(Guid.NewGuid(), before.Revision, version ?? rules.Version, action,
                ticket ?? before.Attempt.Id, action is Begin or Win or OfflineWin ? id ?? course.Id : 0,
                left, coins, stickers);
            var authority = new EconomyAuthority(rules, courses, save, app);
            var receipt = await authority.ExecuteAsync(request, request.Hash(proofPlayer ?? save.PlayerId));
            long expected = before.Revision + (status == EconomyStatus.Applied ? 1 : 0);
            if (receipt.Status != status || account.Receipt.Revision != expected)
                throw new Exception($"Unexpected {action} at revision {before.Revision}: {receipt.Status}.");
            return receipt;
        }

        var batch = (await Send(PrepareOffline)).Offline;
        var ticket = batch.Ticket(0);
        await Send(PrepareOffline, EconomyStatus.Rejected);
        await Send(OfflineWin, EconomyStatus.Unverified, ticket: ticket, id: 500);
        account.PreviousStars = 0;
        await Send(OfflineWin, EconomyStatus.Rejected, ticket: ticket);
        account.PreviousStars = 1;
        await Send(OfflineWin, EconomyStatus.Rejected, ticket: batch.Ticket(1));
        await Send(OfflineWin, EconomyStatus.RulesChanged, ticket: ticket, version: rules.Version + 1);
        await Send(OfflineWin, EconomyStatus.Rejected, ticket: ticket, left: course.MoveLimit);
        await Send(OfflineWin, EconomyStatus.Unverified, ticket: ticket, proofPlayer: "project/other/player");
        await Send(Begin);
        await Send(OfflineWin, EconomyStatus.Rejected, ticket: ticket);
        await Send(Win, EconomyStatus.Rejected, left: course.MoveLimit);
        await Send(Win, EconomyStatus.Rejected, coins: course.AvailableCoinPickups + 1);
        await Send(Win, EconomyStatus.Rejected, stickers: ~course.AvailableStickerBits);
        await Send(Win, EconomyStatus.RulesChanged, version: rules.Version + 1);
        await Send(Win, EconomyStatus.Unverified, proofPlayer: "project/other/player");
        var first = await Send(Win, left: afterOne, coins: 1, stickers: 4);
        if (!first.Win.FirstClear || first.Win.NewStickers != 1 || first.Attempt.Id != Guid.Empty)
            throw new Exception("The first win did not commit its rewards and close the attempt.");

        await Send(Begin);
        await Send(Undo);
        await Send(HoleMagnet);
        await Send(HoleMagnet, EconomyStatus.Rejected);
        var continued = await Send(EconomyAction.Continue);
        if (continued.DiamondsDelta.Amount != -rules.Continues.Price(0).Amount)
            throw new Exception("Continue did not charge its configured price.");
        await Send(Win, EconomyStatus.Rejected, left: rules.Continues.ExtraMoves);
        var won = await Send(Win, left: rules.Continues.ExtraMoves - 1, coins: 1);
        if (won.Win.FirstClear || won.Win.NewStickers != 0 || won.Win.Stars != 1)
            throw new Exception("A continued win exceeded one star or repeated first-clear rewards.");

        var offline = await Send(OfflineWin, ticket: ticket, left: afterOne, stickers: 4);
        if (offline.Offline.Used != 1 || offline.LastWinHash != offline.RequestHash || offline.Win.NewStickers != 0)
            throw new Exception("Offline settlement lost the ticket or repeated the album grant.");
        var retry = new EconomyRequest(offline.RequestId, won.Revision, rules.Version, OfflineWin,
            ticket, course.Id, afterOne, stickerBits: 4);
        var store = new CloudSaveTransactions(http, "project", "environment", "player");
        var settlement = new EconomyAuthority(rules, courses, store, app);
        if (!(await settlement.ExecuteAsync(retry, retry.Hash(store.PlayerId))).Equals(offline) || store.CommittedValues != null)
            throw new Exception("Retrying the same ticket paid twice.");
        await Send(OfflineWin, EconomyStatus.Rejected, ticket: ticket);
        for (int i = 1; i < OfflineBatch.Capacity; i++)
            await Send(OfflineWin, ticket: batch.Ticket(i));
        await Send(OfflineWin, EconomyStatus.Rejected, ticket: ticket);
        await Send(PrepareOffline);
        await Send(OfflineWin, EconomyStatus.Rejected, ticket: ticket);
    }

    private sealed class Integrity : IEconomyVerifier
    {
        public ValueTask<bool> VerifyAsync(string requestHash, string proof) => new(requestHash == proof);
    }

    internal sealed class Account : HttpMessageHandler
    {
        private readonly Dictionary<string, JsonElement> _values = new();

        public Account()
        {
            PreviousStars = 1;
            Coins = Diamonds = 1000;
        }
        public int PreviousStars { set => _values[SaveKeys.BestStars(500).Name] = JsonSerializer.SerializeToElement(value); }
        public EconomyReceipt Receipt { get; private set; }
        public int Reads { get; private set; }
        public int Coins
        {
            get => _values[SaveKeys.Coins.Name].GetInt32();
            set => _values[SaveKeys.Coins.Name] = JsonSerializer.SerializeToElement(value);
        }
        public int Diamonds
        {
            get => _values[SaveKeys.Diamonds.Name].GetInt32();
            set => _values[SaveKeys.Diamonds.Name] = JsonSerializer.SerializeToElement(value);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            const string path = "/v1/data/projects/project/players/player/protected/";
            var uri = request.RequestUri;
            string receiptKey = SaveKeys.LastReceipt.Name;
            string writeLock = "lock" + Receipt.Revision;
            if (request.Method == HttpMethod.Get && uri.AbsolutePath == path + "items")
            {
                Reads++;
                var keys = System.Web.HttpUtility.ParseQueryString(uri.Query).GetValues("keys");
                var results = new List<object> { new { key = receiptKey, value = Receipt, writeLock } };
                foreach (var (key, value) in _values)
                    if (keys == null || keys.Contains(key))
                        results.Add(new { key, value });
                return new HttpResponseMessage { Content = JsonContent.Create(new { results }, options: JsonSerializerOptions.Default) };
            }

            if (request.Method != HttpMethod.Post || uri.AbsolutePath != path + "item-batch")
                throw new Exception("Unexpected protected write.");
            var body = await request.Content.ReadFromJsonAsync<JsonElement>(token);
            var batch = body.GetProperty("data");
            if (batch[0].GetProperty("key").GetString() != receiptKey ||
                batch[0].GetProperty("writeLock").GetString() != writeLock)
                return new HttpResponseMessage(HttpStatusCode.Conflict);
            Receipt = batch[0].GetProperty("value").Deserialize<EconomyReceipt>();
            foreach (var row in batch.EnumerateArray().Skip(1))
                _values[row.GetProperty("key").GetString()] = row.GetProperty("value");
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
