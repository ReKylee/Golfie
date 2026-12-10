using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Unity.Services.CloudSave.Model;

namespace Golfie.Cloud
{
    public sealed partial class PurchaseReviewQueue
    {
        private static PurchaseReviewReport DecodeReport(object value) => value is PurchaseReviewReport report
            ? report : JToken.FromObject(value).ToObject<PurchaseReviewReport>()
                ?? throw new InvalidDataException("Cloud Save returned an invalid purchase review.");

        private static PurchaseReviewEntry DecodeEntry(string customId, IEnumerable<Item> items)
        {
            var entry = new PurchaseReviewEntry { CustomId = customId };
            foreach (var item in items)
            {
                if (item.Key == ReportKey) entry.Report = DecodeReport(item.Value);
                else if (item.Key == ReviewKey)
                    entry.Review = item.Value is PurchaseReviewResolution review ? review
                        : JToken.FromObject(item.Value).ToObject<PurchaseReviewResolution>();
            }
            return entry;
        }
    }
}
