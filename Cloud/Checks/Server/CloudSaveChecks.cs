using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Courses;
using Golfie.Economy;
using Golfie.Save;

internal static class CloudSaveChecks
{
    internal sealed class Billing(VerifiedPurchase purchase) : IPurchaseVerifier
    {
        public int Acknowledgements;
        public bool Unavailable;

        public Task<VerifiedPurchase> VerifyAsync(string playerId, string uSku, string evidence,
            CancellationToken cancellationToken = default) => Task.FromResult(purchase);

        public Task AcknowledgeAsync(VerifiedPurchase order, string evidence)
        {
            Require(order == purchase && !order.AlreadyAcknowledged);
            ++Acknowledgements;
            if (Unavailable) throw new HttpRequestException("Store unavailable.");
            return Task.CompletedTask;
        }
    }

    internal sealed class Integrity : IEconomyVerifier
    {
        public ValueTask<bool> VerifyAsync(string requestHash, string proof) => new(proof == "valid");
    }

    private sealed class Ledger : IPurchaseLedger
    {
        private readonly Dictionary<string, (string Player, string CatalogListingId, string USku, int Version)> _owners = new();
        public readonly HashSet<string> Completed = new();
        public bool Offline;

        public Task<PurchaseState> ReserveAsync(string orderHash, string playerId, string catalogListingId, string uSku, int rulesVersion)
        {
            _owners.TryAdd(orderHash, (playerId, catalogListingId, uSku, rulesVersion));
            var owner = _owners[orderHash];
            if (owner != (playerId, catalogListingId, uSku, rulesVersion))
                return Task.FromResult(PurchaseState.Rejected);
            return Task.FromResult(Completed.Contains(orderHash) ? PurchaseState.Fulfilled : PurchaseState.Reserved);
        }

        public Task<bool> IsFulfilledAsync(string orderHash, string playerId, string catalogListingId, string uSku, int rulesVersion) =>
            Task.FromResult(Completed.Contains(orderHash) && _owners[orderHash] == (playerId, catalogListingId, uSku, rulesVersion));

        public Task CompleteAsync(string orderHash, string playerId)
        {
            if (Offline)
                throw new IOException("Ledger unavailable.");
            Require(_owners[orderHash].Player == playerId);
            Completed.Add(orderHash);
            return Task.CompletedTask;
        }
    }

    internal sealed class Service(string player = "player") : HttpMessageHandler
    {
        public EconomyReceipt Receipt;
        public bool MissingLock;
        public int Reads;
        public string LastQuery;
        public bool Conflict;
        public int Diamonds = 12;
        public int Coins = 90;
        public string Marker;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri;
            string path = $"/v1/data/projects/project/players/{player}/protected/";
            Require(uri.Host == "cloud-save.services.api.unity.com" && uri.AbsolutePath.StartsWith(path));
            if (request.Method == HttpMethod.Get && uri.AbsolutePath == path + "items")
            {
                Reads++;
                LastQuery = uri.Query;
                string token = MissingLock ? null : "lock" + Receipt.Revision;
                var head = new { key = "eco_v2_receipt", value = Receipt, writeLock = token };
                switch (uri.Query)
                {
                    case "?keys=eco_v2_receipt":
                    case "?keys=eco_v2_receipt&keys=eco_v2_course_102_stars&keys=eco_v2_course_500_stars":
                    case var query when query.StartsWith("?keys=eco_v2_receipt&keys=eco_v2_coins&keys=eco_v2_free_used_", StringComparison.Ordinal):
                        return Json(new { results = new[] { head } });
                    case "?keys=eco_v2_receipt&keys=eco_v2_coins&keys=eco_v2_item_com_theclub_golfie_ball_01":
                        return Json(new { results = new object[] { head, new { key = "eco_v2_coins", value = 40 } } });
                    case "?keys=eco_v2_receipt&keys=eco_v2_coins&keys=eco_v2_diamonds&keys=eco_v2_item_com_theclub_golfie_ball_02":
                        return Json(new { results = new object[] { head, new { key = "eco_v2_coins", value = 40 },
                            new { key = "eco_v2_diamonds", value = Diamonds } } });
                    case "?keys=eco_v2_receipt&keys=eco_v2_coins&keys=eco_v2_diamonds":
                        return Json(new { results = new[] { head } });
                    case "?keys=eco_v2_receipt&keys=eco_v2_course_103_first_win&keys=eco_v2_coins&keys=eco_v2_diamonds":
                        return Json(new { results = new object[] { head, new { key = "eco_v2_course_103_first_win",
                            value = (int)(DateTimeOffset.UtcNow - SaveKeys.FirstWinEpoch).TotalSeconds } } });
                    case "?keys=eco_v2_receipt&keys=eco_v2_coins&keys=eco_v2_diamonds&keys=eco_last_purchase":
                        var results = new List<object> { head, new { key = "eco_v2_diamonds", value = Diamonds },
                            new { key = "eco_v2_coins", value = Coins } };
                        if (Marker != null)
                            results.Add(new { key = "eco_last_purchase", value = Marker });
                        return Json(new { results });
                    case "?keys=eco_v2_receipt&keys=eco_v2_daily_last_day&keys=eco_v2_daily_streak&keys=eco_v2_coins&keys=eco_v2_diamonds":
                        return Json(new { results = new object[] { head, new { key = "eco_v2_coins", value = 40 },
                            new { key = "eco_v2_daily_last_day", value = 100 }, new { key = "eco_v2_daily_streak", value = 1 } } });
                    case "?keys=eco_v2_receipt&keys=eco_v2_course_103_stars&keys=eco_v2_course_103_first_win&keys=eco_v2_stickers&keys=eco_v2_xp&keys=eco_v2_coins&keys=eco_v2_diamonds":
                        return Json(new { results = new object[] { head,
                            new { key = "eco_v2_course_103_stars", value = 2 } } });
                    default:
                        throw new Exception("Unexpected Cloud Save query.");
                }
            }

            Require(request.Method == HttpMethod.Post && uri.AbsolutePath == path + "item-batch");
            using var batch = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
            var rows = batch.RootElement.GetProperty("data");
            Require(rows[0].GetProperty("key").GetString() == "eco_v2_receipt");
            if (Conflict || rows[0].GetProperty("writeLock").GetString() != "lock" + Receipt.Revision)
                return new HttpResponseMessage(HttpStatusCode.Conflict);
            Receipt = rows[0].GetProperty("value").Deserialize<EconomyReceipt>();
            var changes = rows.EnumerateArray().Skip(1).ToDictionary(
                row => row.GetProperty("key").GetString(), row => row.GetProperty("value"));
            if (Receipt.Action == EconomyAction.Buy)
            {
                Require(changes.Count == 3 && changes["eco_v2_item_com_theclub_golfie_ball_02"].GetInt32() == 1 &&
                    changes["eco_v2_coins"].GetInt32() == 20 && changes["eco_v2_diamonds"].GetInt32() == 0);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
            if (Receipt.Action == EconomyAction.Redeem)
            {
                Require(changes.Count == 3 && changes["eco_last_purchase"].GetString() == Receipt.RequestHash);
                Coins = changes["eco_v2_coins"].GetInt32();
                Diamonds = changes["eco_v2_diamonds"].GetInt32();
                Marker = Receipt.RequestHash;
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
            if (Receipt.Action == EconomyAction.Abandon)
            {
                Require(rows.GetArrayLength() == 1);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }
            Require(rows.GetArrayLength() == 3);
            bool gift = Receipt.Action == EconomyAction.DailyGift;
            Require(rows[1].GetProperty("key").GetString() == "eco_v2_coins" && rows[1].GetProperty("value").GetInt32() == (gift ? 90 : 20));
            Require(rows[2].GetProperty("key").GetString() == (gift ? "eco_v2_daily_last_day" : "eco_v2_item_com_theclub_golfie_ball_01")
                && rows[2].GetProperty("value").GetInt32() == (gift ? 102 : 1));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        private static HttpResponseMessage Json(object data) =>
            new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(data)) };
    }

    public static async Task RunAsync(Economy rules, CourseCatalog courses, VerifiedPurchase paid, IapPayouts payouts)
    {
        var service = new Service();
        using var http = new HttpClient(service);
        var store = new CloudSaveTransactions(http, "project", "environment", "player");
        await store.PrepareAsync(null, rules, courses);
        var initial = store.Load(SaveKeys.LastReceipt);
        Require(store.PlayerId == "project/environment/player" && initial.Equals(default(EconomyReceipt)));
        Require(initial.DiamondsDelta == Currency.Diamonds(0) && initial.Win.Diamonds == Currency.Diamonds(0));
        Require(service.Reads == 1 && service.LastQuery == "?keys=eco_v2_receipt");

        foreach (var (action, booster) in new[] { (EconomyAction.Undo, rules.Undo), (EconomyAction.HoleMagnet, rules.HoleMagnet) })
        {
            await store.PrepareAsync(new EconomyRequest(Guid.NewGuid(), 0, rules.Version, action), rules, courses);
            string sku = booster.USku.Replace('.', '_');
            Require(service.LastQuery == $"?keys=eco_v2_receipt&keys=eco_v2_coins&keys=eco_v2_free_used_{sku}&keys=eco_v2_free_week_{sku}");
            var (used, week) = SaveKeys.FreeUses(booster);
            Require(store.Load(used) == 0 && store.Load(week) == -1);
        }

        // A .NET build must reject provisional courses and missing proof before calling Google.
        var authority = new EconomyAuthority(rules, courses, store,
            new PlayIntegrityVerifier(http, "com.example.test", new byte[32], new long[] { 1 }));
        var request = new EconomyRequest(Guid.NewGuid(), 0, rules.Version, EconomyAction.Begin, courseId: 500);
        Require((await authority.ExecuteAsync(request, "valid")).Status == EconomyStatus.Unverified);
        Require(service.LastQuery == "?keys=eco_v2_receipt");
        var locked = new EconomyRequest(Guid.NewGuid(), 0, rules.Version, EconomyAction.Begin, courseId: 102);
        Require((await new EconomyAuthority(rules, courses, store, new Integrity()).ExecuteAsync(locked, "valid")).Status == EconomyStatus.Rejected);
        Require(store.Load(SaveKeys.BestStars(500)) == 0 && store.Load(SaveKeys.BestStars(102)) == 0);
        var unknown = new EconomyRequest(locked.RequestId, 0, rules.Version, EconomyAction.Begin, courseId: 999);
        Require(locked.Hash(store.PlayerId) != unknown.Hash(store.PlayerId));
        Require((await authority.ExecuteAsync(unknown, "valid")).Status == EconomyStatus.Rejected);
        Require(service.LastQuery == "?keys=eco_v2_receipt");
        request = new EconomyRequest(Guid.NewGuid(), 0, rules.Version, EconomyAction.DailyGift);
        int reads = service.Reads;
        Require((await authority.ExecuteAsync(request, null)).Status == EconomyStatus.Unverified);
        Require(service.Reads == reads + 1 && service.LastQuery.Contains("eco_v2_daily_last_day"));

        request = new EconomyRequest(Guid.NewGuid(), 0, rules.Version, EconomyAction.Buy, catalogListingId: "ball_01", uSku: "com.theclub.golfie.ball.01");
        await store.PrepareAsync(request, rules, courses);
        Require(service.Reads == reads + 2 && store.Load(SaveKeys.Coins) == 40 && store.Load(SaveKeys.ItemCount("com.theclub.golfie.ball.01")) == 0);
        try { store.Load(SaveKeys.Experience); throw new Exception("Unrequested key defaulted silently."); }
        catch (KeyNotFoundException) { }

        var changes = new Dictionary<ProgressKey<int>, int> { [SaveKeys.Coins] = 20, [SaveKeys.ItemCount("com.theclub.golfie.ball.01")] = 1 };
        var receipt = new EconomyReceipt(EconomyStatus.Applied, Guid.NewGuid(), 1, new string('a', 43),
            win: new WinPayout(2, true, 1, 100, Currency.Coins(80), Currency.Diamonds(1)));
        Require(await store.TryCommitAsync(0, receipt, changes));
        Require(!await store.TryCommitAsync(0, receipt, changes));
        await store.PrepareAsync(null, rules, courses);
        Require(store.Load(SaveKeys.LastReceipt).Equals(receipt));

        service.Receipt = new EconomyReceipt(EconomyStatus.Applied, Guid.NewGuid(), 1, receipt.RequestHash,
            attempt: new AttemptState(Guid.NewGuid(), 103, rules.Version, 0));
        request = new EconomyRequest(Guid.NewGuid(), 1, rules.Version, EconomyAction.Win, service.Receipt.Attempt.Id, 103);
        reads = service.Reads;
        await store.PrepareAsync(request, rules, courses);
        Require(service.Reads == reads + 1 && store.Load(SaveKeys.BestStars(103)) == 2);
        Require((await authority.ExecuteAsync(request, "valid")).Status == EconomyStatus.Unverified);
        var undo = new EconomyRequest(Guid.NewGuid(), 1, rules.Version, EconomyAction.Undo, request.AttemptId);
        Require((await authority.ExecuteAsync(undo, "valid")).Status == EconomyStatus.Unverified);
        var mismatch = new EconomyRequest(Guid.NewGuid(), 1, rules.Version, EconomyAction.Win, request.AttemptId, 999);
        Require((await authority.ExecuteAsync(mismatch, "valid")).Status == EconomyStatus.Rejected);
        var win = new EconomyReceipt(EconomyStatus.Applied, request.RequestId, 2, request.Hash(store.PlayerId), EconomyAction.Win);
        service.Receipt = win;
        Require((await authority.ExecuteAsync(request, "valid")).Equals(win));
        var competing = new EconomyRequest(Guid.NewGuid(), 1, rules.Version, EconomyAction.Win, request.AttemptId, 103);
        Require((await authority.ExecuteAsync(competing, "valid")).Status == EconomyStatus.Conflict);

        // Skipping a day restarts at day one. The streak already equals one and must stay out of the batch.
        service.Receipt = receipt;
        authority = new EconomyAuthority(rules, courses, store, new Integrity(), () => DateTimeOffset.UnixEpoch.AddDays(102));
        request = new EconomyRequest(Guid.NewGuid(), 1, rules.Version, EconomyAction.DailyGift);
        Require((await authority.ExecuteAsync(request, "valid")).Status == EconomyStatus.Applied);
        Require(store.CommittedValues.Count == 2 && store.CommittedValues[SaveKeys.DailyRewardLastDay.Name] == 102);
        Require((await authority.ExecuteAsync(request, "valid")).Status == EconomyStatus.Applied &&
            store.CommittedValues == null);

        foreach (var action in new[] { EconomyAction.Buy, EconomyAction.Redeem })
        {
            request = new EconomyRequest(Guid.NewGuid(), 2, rules.Version, action, catalogListingId: "mixed_pack", uSku: paid.USku);
            Require((await authority.ExecuteAsync(request, "valid")).Status != EconomyStatus.Applied);
        }

        request = new EconomyRequest(Guid.NewGuid(), 2, rules.Version, EconomyAction.Buy,
            catalogListingId: "mixed_ball", uSku: "com.theclub.golfie.ball.02");
        var stale = new EconomyRequest(request.RequestId, 2, rules.Version, EconomyAction.Buy,
            catalogListingId: request.CatalogListingId, uSku: "com.theclub.golfie.ball.01");
        Require(stale.Hash(store.PlayerId) != request.Hash(store.PlayerId) &&
            (await authority.ExecuteAsync(stale, "valid")).Status == EconomyStatus.Rejected);
        service.Diamonds = 4;
        Require((await authority.ExecuteAsync(request, "valid")).Status == EconomyStatus.Rejected && service.Receipt.Revision == 2);
        service.Diamonds = 5;
        var bought = await authority.ExecuteAsync(request, "valid");
        Require(bought.Status == EconomyStatus.Applied && bought.CoinsDelta == Currency.Coins(-20) && bought.DiamondsDelta == Currency.Diamonds(-5));

        service.MissingLock = true;
        try { await store.PrepareAsync(null, rules, courses); throw new Exception("Missing write lock was accepted."); }
        catch (InvalidDataException) { }
        await CheckPurchasesAsync(rules, courses, paid, payouts);
        await CheckNonConsumableAsync(rules, payouts);
        await AccountChecks.RunAsync();
    }

    private static async Task CheckNonConsumableAsync(Economy rules, IapPayouts payouts)
    {
        const string listing = "premium_skin", sku = "com.theclub.golfie.premium.skin";
        using var http = new HttpClient(new GameplayChecks.Account());
        var store = new CloudSaveTransactions(http, "project", "environment", "player");
        var ledger = new Ledger { Offline = true };
        var order = new VerifiedPurchase("GooglePlay", "skin-order", store.PlayerId, sku);
        var billing = new Billing(order);
        var authority = new PurchaseAuthority(payouts, store, new Integrity(), billing, ledger);
        Require(await store.PreflightAsync(rules, listing, sku));
        try { await authority.RedeemAsync(listing, sku, "token", "valid"); throw new Exception("Unconfirmed skin order accepted."); }
        catch (IOException) { }
        Require(billing.Acknowledgements == 0 && !await store.PreflightAsync(rules, listing, sku));

        // Ownership blocks another checkout, but recovery must acknowledge the original order.
        ledger.Offline = false;
        Require(await authority.RedeemAsync(listing, sku, "token", "valid") == Redemption.AlreadyGranted);
        Require(billing.Acknowledgements == 1 && ledger.Completed.Contains(order.LedgerKey) &&
            store.Load(SaveKeys.ItemCount(sku)) == 1 && store.Load(SaveKeys.LastReceipt).Revision == 1);
    }

    private static async Task CheckPurchasesAsync(Economy rules, CourseCatalog courses, VerifiedPurchase paid, IapPayouts payouts)
    {
        var service = new Service();
        using var http = new HttpClient(service);
        var store = new CloudSaveTransactions(http, "project", "environment", "player");
        var ledger = new Ledger();
        const string listing = "mixed_pack";
        const string otherSku = "com.theclub.golfie.other";
        string sku = paid.USku;
        PurchaseAuthority Authority(CloudSaveTransactions account, VerifiedPurchase order) =>
            new(payouts, account, new Integrity(), new Billing(order), ledger);
        var billing = new Billing(paid);
        var authority = new PurchaseAuthority(payouts, store, new Integrity(), billing, ledger);
        var settled = Authority(store, paid with { AlreadyAcknowledged = true });
        Require(await settled.RedeemAsync(listing, sku, "token", "valid") == Redemption.Rejected);
        Require(await authority.RedeemAsync(listing, sku, "token", null) == Redemption.Rejected);
        Require(await authority.RedeemAsync(listing, sku, "token", "invalid") == Redemption.Rejected);
        Require(await Authority(store, null).RedeemAsync(listing, sku, "token", "valid") == Redemption.Rejected);
        Require(await authority.RedeemAsync("", sku, "token", "valid") == Redemption.Rejected);
        Require(await authority.RedeemAsync("other", sku, "token", "valid") == Redemption.Rejected);
        Require(await authority.RedeemAsync("other", otherSku, "token", "valid") == Redemption.Rejected);
        Require(await authority.RedeemAsync("ball_01", "com.theclub.golfie.ball.01", "token", "valid") == Redemption.Rejected);
        Require(service.Reads == 0);

        Require(!await store.PreflightAsync(rules, listing, sku)); // Closed listing.
        Require(!await store.PreflightAsync(rules, "other", sku));
        Require(await store.PreflightAsync(rules, "other", otherSku));
        var attempt = new AttemptState(Guid.NewGuid(), 103, rules.Version, 0);
        var offline = new OfflineBatch(Guid.NewGuid(), rules.Version, 1);
        service.Receipt = new EconomyReceipt(EconomyStatus.Applied, Guid.NewGuid(), 1, "previous",
            attempt: attempt, offline: offline, lastWinHash: "prior-win");
        Require(!await store.PreflightAsync(rules, "other", otherSku)); // No checkout during a level.
        service.Marker = new string('a', 64);
        Require(payouts.TryGet(listing, sku, out var payout));
        try { await ((IPurchaseStore)store).PreparePurchaseAsync(payout.Item); throw new Exception("Invalid marker accepted."); }
        catch (InvalidDataException) { }
        service.Marker = null;
        service.Diamonds = int.MaxValue;
        Require(await authority.RedeemAsync(listing, sku, "token", "valid") == Redemption.Blocked);
        Require(service.Receipt.Revision == 1 && service.Coins == 90 && service.Marker == null);
        service.Diamonds = 12;
        service.Conflict = true;
        Require(await authority.RedeemAsync(listing, sku, "token", "valid") == Redemption.Retry);
        service.Conflict = false;

        // Lose ledger completion after the protected batch has committed.
        ledger.Offline = true;
        try { await authority.RedeemAsync(listing, sku, "token", "valid"); throw new Exception("Unconfirmed purchase accepted."); }
        catch (IOException) { }
        var purchase = service.Receipt;
        Require(purchase.Revision == 2 && purchase.Attempt.Equals(attempt) && purchase.USku == sku && purchase.CatalogListingId == listing &&
            purchase.CoinsDelta == Currency.Coins(1250) && purchase.DiamondsDelta == Currency.Diamonds(5));
        Require(service.Coins == 1340 && service.Diamonds == 17 && ledger.Completed.Count == 0 && billing.Acknowledgements == 0);
        try { await store.TryCommitAsync(1, purchase, new Dictionary<ProgressKey<int>, int>()); throw new Exception("Unmarked purchase accepted."); }
        catch (ArgumentException) { }

        var gameplay = new EconomyAuthority(rules, courses, store, new Integrity());
        var abandon = new EconomyRequest(Guid.NewGuid(), 2, rules.Version, EconomyAction.Abandon, attempt.Id);
        Require((await gameplay.ExecuteAsync(abandon, "valid")).Status == EconomyStatus.Applied);
        Require(service.Marker == purchase.RequestHash && service.Receipt.Offline.Equals(offline) &&
            service.Receipt.LastWinHash == "prior-win");

        // A different paid order must reconcile the old marker before replacing it.
        store = new CloudSaveTransactions(http, "project", "environment", "player");
        var second = new VerifiedPurchase(paid.Provider, new string('B', 64), paid.PlayerId, sku);
        var nextBilling = new Billing(second);
        var next = new PurchaseAuthority(payouts, store, new Integrity(), nextBilling, ledger);
        try { await next.RedeemAsync("mixed_pack_sale", sku, "second", "valid"); throw new Exception("Lost marker."); }
        catch (IOException) { }
        Require(service.Marker == purchase.RequestHash && service.Receipt.Revision == 3);
        ledger.Offline = false;
        Require(await next.RedeemAsync("mixed_pack_sale", sku, "second", "valid") == Redemption.Granted && nextBilling.Acknowledgements == 1);
        Require(store.Load(SaveKeys.LastReceipt).Equals(service.Receipt) && store.CommittedValues.Count == 2 &&
            store.CommittedValues[SaveKeys.Coins.Name] == service.Coins);
        Require(service.Marker != purchase.RequestHash && ledger.Completed.Count == 2 &&
            service.Receipt.USku == sku && service.Receipt.CatalogListingId == "mixed_pack_sale");
        Require(await authority.RedeemAsync("mixed_pack_sale", sku, "token", "valid") == Redemption.Rejected);
        billing.Unavailable = true;
        try { await authority.RedeemAsync(listing, sku, "token", "valid"); throw new Exception("Store failure ignored."); }
        catch (HttpRequestException) { }
        billing.Unavailable = false;
        Require(await authority.RedeemAsync(listing, sku, "token", "valid") == Redemption.AlreadyGranted && billing.Acknowledgements == 2);
        int reads = service.Reads;
        Require(await settled.RedeemAsync(listing, sku, "token", "valid") == Redemption.AlreadyGranted && service.Reads == reads);
        Require(service.Receipt.Revision == 4 && service.Coins == 2590 && service.Diamonds == 22);

        var otherService = new Service("other");
        using var otherHttp = new HttpClient(otherService);
        var other = new CloudSaveTransactions(otherHttp, "project", "environment", "other");
        Require(await Authority(other, paid).RedeemAsync(listing, sku, "token", "valid") == Redemption.Rejected && otherService.Reads == 0);
        var rebound = new VerifiedPurchase(paid.Provider, paid.PurchaseKey, other.PlayerId, sku);
        Require(await Authority(other, rebound).RedeemAsync(listing, sku, "token", "valid") == Redemption.Rejected && otherService.Receipt.Revision == 0);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new Exception("Cloud Save protocol check failed.");
    }
}
