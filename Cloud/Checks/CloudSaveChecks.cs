using System;
using System.Collections.Generic;
using System.IO;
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
    private sealed class Verified : IEconomyVerifier
    {
        public ValueTask<bool> VerifyAsync(string player, EconomyRequest request, string hash,
            AttemptState attempt, string proof) => new(true);
    }

    private sealed class Service : HttpMessageHandler
    {
        public EconomyReceipt Receipt;
        public EconomyReceipt? ConcurrentWin;
        public bool MissingLock, ChangeDuringRead;
        public int Reads;
        public string LastQuery;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri;
            const string path = "/v1/data/projects/project/players/player/protected/";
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
                    case "?keys=eco_v2_receipt&keys=eco_v2_coins&keys=eco_v2_free_undos_used&keys=eco_v2_last_free_undo_week":
                        return Json(new { results = new[] { head } });
                    case "?keys=eco_v2_receipt&keys=eco_v2_coins&keys=eco_v2_owned_skin_ball_01":
                        return Json(new { results = new object[] { head, new { key = "eco_v2_coins", value = 40 } } });
                    case "?keys=eco_v2_receipt&keys=eco_v2_daily_last_day&keys=eco_v2_daily_streak&keys=eco_v2_coins&keys=eco_v2_diamonds":
                        return Json(new { results = new object[] { head, new { key = "eco_v2_coins", value = 40 },
                            new { key = "eco_v2_daily_last_day", value = 100 }, new { key = "eco_v2_daily_streak", value = 1 } } });
                    case "?keys=eco_v2_receipt&keys=eco_v2_course_103_stars&keys=eco_v2_stickers&keys=eco_v2_xp&keys=eco_v2_coins&keys=eco_v2_diamonds":
                        return Json(new { results = new object[] { head with {
                            value = ConcurrentWin ?? Receipt, writeLock = ChangeDuringRead ? "changed" : token },
                            new { key = "eco_v2_course_103_stars", value = 2 } } });
                    default:
                        throw new Exception("Unexpected Cloud Save query.");
                }
            }

            Require(request.Method == HttpMethod.Post && uri.AbsolutePath == path + "item-batch");
            using var batch = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
            var rows = batch.RootElement.GetProperty("data");
            Require(rows.GetArrayLength() == 3 && rows[0].GetProperty("key").GetString() == "eco_v2_receipt");
            if (rows[0].GetProperty("writeLock").GetString() != "lock" + Receipt.Revision)
                return new HttpResponseMessage(HttpStatusCode.Conflict);
            Receipt = rows[0].GetProperty("value").Deserialize<EconomyReceipt>();
            bool gift = Receipt.Action == EconomyAction.DailyGift;
            Require(rows[1].GetProperty("key").GetString() == "eco_v2_coins" && rows[1].GetProperty("value").GetInt32() == (gift ? 90 : 20));
            Require(rows[2].GetProperty("key").GetString() == (gift ? "eco_v2_daily_last_day" : "eco_v2_owned_skin_ball_01")
                && rows[2].GetProperty("value").GetInt32() == (gift ? 102 : 1));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        private static HttpResponseMessage Json(object data) =>
            new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(data)) };
    }

    public static async Task RunAsync(Economy rules, CourseCatalog courses)
    {
        var service = new Service();
        using var http = new HttpClient(service);
        var store = new CloudSaveTransactions(http, "project", "environment", "player");
        await store.PrepareAsync(null, rules, courses);
        var initial = store.Load(SaveKeys.LastReceipt);
        Require(store.PlayerId == "project/environment/player" && initial.Revision == 0);
        Require(service.Reads == 1 && service.LastQuery == "?keys=eco_v2_receipt");

        await store.PrepareAsync(new EconomyRequest(Guid.NewGuid(), 0, rules.Version, EconomyAction.Undo), rules, courses);
        Require(store.Load(SaveKeys.LastFreeUndoWeek) == -1);

        // A .NET build must reject provisional courses and missing proof before calling Google.
        var authority = new EconomyAuthority(rules, courses, store,
            new PlayIntegrityVerifier(http, "com.example.test", new byte[32], new long[] { 1 }));
        var request = new EconomyRequest(Guid.NewGuid(), 0, rules.Version, EconomyAction.Begin, courseId: 500);
        Require((await authority.ExecuteAsync(request, "token")).Status == EconomyStatus.Unverified);
        Require(service.LastQuery == "?keys=eco_v2_receipt");
        var locked = new EconomyRequest(Guid.NewGuid(), 0, rules.Version, EconomyAction.Begin, courseId: 102);
        Require((await new EconomyAuthority(rules, courses, store, new Verified()).ExecuteAsync(locked, "token")).Status == EconomyStatus.Rejected);
        Require(store.Load(SaveKeys.Course(500).BestStars) == 0 && store.Load(SaveKeys.Course(102).BestStars) == 0);
        var unknown = new EconomyRequest(locked.RequestId, 0, rules.Version, EconomyAction.Begin, courseId: 999);
        Require(locked.Hash(store.PlayerId) != unknown.Hash(store.PlayerId));
        Require((await authority.ExecuteAsync(unknown, "token")).Status == EconomyStatus.Rejected);
        Require(service.LastQuery == "?keys=eco_v2_receipt");
        request = new EconomyRequest(Guid.NewGuid(), 0, rules.Version, EconomyAction.DailyGift);
        int reads = service.Reads;
        Require((await authority.ExecuteAsync(request, null)).Status == EconomyStatus.Unverified);
        Require(service.Reads == reads + 1 && service.LastQuery.Contains("eco_v2_daily_last_day"));

        request = new EconomyRequest(Guid.NewGuid(), 0, rules.Version, EconomyAction.Buy, purchaseId: "ball_01");
        await store.PrepareAsync(request, rules, courses);
        Require(service.Reads == reads + 2 && store.Load(SaveKeys.Coins) == 40 && store.Load(SaveKeys.OwnsSkin("ball_01")) == 0);
        try { store.Load(SaveKeys.Experience); throw new Exception("Unrequested key defaulted silently."); }
        catch (KeyNotFoundException) { }

        var changes = new Dictionary<ProgressKey<int>, int> { [SaveKeys.Coins] = 20, [SaveKeys.OwnsSkin("ball_01")] = 1 };
        var receipt = new EconomyReceipt(EconomyStatus.Applied, Guid.NewGuid(), 1, new string('a', 43),
            win: new WinPayout(2, true, 1, 100, 80, 0));
        Require(await store.TryCommitAsync(0, receipt, changes));
        Require(!await store.TryCommitAsync(0, receipt, changes));
        await store.PrepareAsync(null, rules, courses);
        Require(store.Load(SaveKeys.LastReceipt).Equals(receipt));

        service.Receipt = new EconomyReceipt(EconomyStatus.Applied, Guid.NewGuid(), 1, receipt.RequestHash,
            attempt: new AttemptState(Guid.NewGuid(), 103, rules.Version, 0));
        request = new EconomyRequest(Guid.NewGuid(), 1, rules.Version, EconomyAction.Win, service.Receipt.Attempt.Id);
        reads = service.Reads;
        await store.PrepareAsync(request, rules, courses);
        Require(service.Reads == reads + 2 && store.Load(SaveKeys.Course(103).BestStars) == 2);
        var stale = new EconomyRequest(Guid.NewGuid(), 0, rules.Version, EconomyAction.Win, service.Receipt.Attempt.Id);
        await store.PrepareAsync(stale, rules, courses);
        Require(service.Reads == reads + 3 && service.LastQuery == "?keys=eco_v2_receipt");
        service.ChangeDuringRead = true;
        try { await store.PrepareAsync(request, rules, courses); throw new Exception("Changed attempt was accepted."); }
        catch (InvalidOperationException) { }
        var win = new EconomyReceipt(EconomyStatus.Applied, request.RequestId, 2, request.Hash(store.PlayerId), EconomyAction.Win);
        service.ConcurrentWin = win;
        Require((await authority.ExecuteAsync(request, "token")).Equals(win));
        try { store.Load(SaveKeys.Course(103).BestStars); throw new Exception("Stale course keys survived a concurrent win."); }
        catch (KeyNotFoundException) { }
        var competing = new EconomyRequest(Guid.NewGuid(), 1, rules.Version, EconomyAction.Win, request.AttemptId);
        Require((await authority.ExecuteAsync(competing, "token")).Status == EconomyStatus.Conflict);
        service.ConcurrentWin = null;
        service.ChangeDuringRead = false;

        // Skipping a day restarts at day one. The streak already equals one and must stay out of the batch.
        service.Receipt = receipt;
        authority = new EconomyAuthority(rules, courses, store, new Verified(), () => DateTimeOffset.UnixEpoch.AddDays(102));
        request = new EconomyRequest(Guid.NewGuid(), 1, rules.Version, EconomyAction.DailyGift);
        Require((await authority.ExecuteAsync(request, "token")).Status == EconomyStatus.Applied);

        service.MissingLock = true;
        try { await store.PrepareAsync(null, rules, courses); throw new Exception("Missing write lock was accepted."); }
        catch (InvalidDataException) { }
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new Exception("Cloud Save protocol check failed.");
    }
}
