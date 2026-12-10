using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Unity.Services.CloudSave.Model;

namespace Golfie.Cloud
{
    public sealed partial class RefundReconciliation
    {
        private static T Read<T>(IEnumerable<Item> items, string key) where T : class
        {
            var item = items.SingleOrDefault(value => value.Key == key);
            return item == null ? null : Decode<T>(item.Value);
        }

        private static T Decode<T>(object value) where T : class =>
            value is T typed ? typed : JToken.FromObject(value).ToObject<T>()
                ?? throw new InvalidDataException("Cloud Save returned an invalid refund record.");
    }
}
