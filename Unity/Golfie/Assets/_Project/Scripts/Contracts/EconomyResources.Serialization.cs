using System;
using Newtonsoft.Json.Linq;

namespace Golfie.Contracts
{
    public static partial class EconomyResources
    {
        /// <summary>
        /// Reads one published domain. Version and optional EndsAt belong to delivery, outside gameplay tuning.
        /// </summary>
        public static object Read(string key, JObject value)
        {
            Type type = TypeOf(key);
            JToken payload = type == typeof(RewardDefinition[]) ? value["Gifts"] : value;
            return payload?.ToObject(type) ?? throw new ArgumentException("Missing economy content: " + key);
        }
    }
}
