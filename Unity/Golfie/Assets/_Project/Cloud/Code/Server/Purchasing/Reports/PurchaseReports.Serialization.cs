using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Unity.Services.CloudSave.Model;

namespace Golfie.Cloud
{
    internal static partial class PurchaseReports
    {
        internal static T Read<T>(List<Item> items, string key) where T : class
        {
            foreach (var item in items)
                if (item.Key == key) return Decode<T>(item.Value);
            return null;
        }

        private static T Decode<T>(object value) where T : class =>
            value is T typed ? typed : (value as JToken ?? JToken.FromObject(value)).ToObject<T>()
                ?? throw new InvalidDataException("Cloud Save returned an invalid purchase report.");
    }
}
