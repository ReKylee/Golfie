using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Economy;

internal static class VoidedOrderChecks
{
    public static async Task RunAsync(PurchaseDbContext db)
    {
        // Persisted key for the Google Play token "voided-token".
        const string hash = "3A91A241B092AC250689653CD2B4B12ABBBB856E4BD228B190ABEE0033DF76D3";
        await db.ReserveAsync(hash, "private-player", "mixed_pack", BillingChecks.PackSku, 1);
        await db.CompleteAsync(hash, "private-player");

        var pages = new Pages();
        using var http = new HttpClient(pages);
        var play = new GooglePlayPurchases(http, "com.golfie");
        var report = await VoidedOrders.ReadAsync(play, db);
        if (report.Count != 1 || report[0] != new VoidedOrder(hash, "mixed_pack", BillingChecks.PackSku, PurchaseState.Fulfilled, DateTimeOffset.UnixEpoch.AddSeconds(2)) ||
            !await db.IsFulfilledAsync(hash, "private-player", "mixed_pack", BillingChecks.PackSku, 1))
            throw new Exception("Reconciliation must report matched voids and leave the ledger intact.");

        pages.Loop = true;
        try
        {
            await VoidedOrders.ReadAsync(play, db);
            throw new Exception("A partial report looked complete.");
        }
        catch (InvalidDataException) { }
    }

    private sealed class Pages : HttpMessageHandler
    {
        public bool Loop;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            const string endpoint = "https://androidpublisher.googleapis.com/androidpublisher/v3/applications/com.golfie/purchases/voidedpurchases?type=0&maxResults=50";
            string url = request.RequestUri.AbsoluteUri;
            if (request.Method != HttpMethod.Get || url != endpoint && url != endpoint + "&token=next%2Bpage")
                throw new Exception("Unexpected reconciliation request.");
            string json = url == endpoint || Loop
                ? """{"voidedPurchases":[{"purchaseToken":"unknown","voidedTimeMillis":"1000"}],"tokenPagination":{"nextPageToken":"next+page"}}"""
                : """{"voidedPurchases":[{"purchaseToken":"voided-token","voidedTimeMillis":"2000"}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}
