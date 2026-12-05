using System;
using System.Collections.Generic;
using System.IO;
using Golfie.Save;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace Golfie.Economy
{
    internal static class WalletJson
    {
        // A missing attempt or ticket must never deserialize as a fresh account.
        private sealed class Contracts : DefaultContractResolver
        {
            protected override JsonObjectContract CreateObjectContract(Type type)
            {
                var contract = base.CreateObjectContract(type);
                contract.ItemRequired = Required.AllowNull;
                return contract;
            }
        }

        internal static readonly JsonSerializer Serializer = new()
        {
            ContractResolver = new Contracts { NamingStrategy = new CamelCaseNamingStrategy() },
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            MissingMemberHandling = MissingMemberHandling.Error
        };

        internal static string Command(EconomyRequest request, string proof) =>
            new JObject { ["request"] = JObject.FromObject(request, Serializer), ["proof"] = proof }.ToString(Formatting.None);

        internal static JObject Parse(string body) =>
            JObject.Parse(body, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });

        internal static (int RulesVersion, EconomyReceipt Receipt, Dictionary<string, int> Values) Account(JObject body)
        {
            if (body?["rulesVersion"]?.Type != JTokenType.Integer || (int)body["rulesVersion"] <= 0 ||
                body["snapshot"] is not JObject snapshot || snapshot["values"] is not JObject rows)
                throw new InvalidDataException("Missing account snapshot.");

            var values = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var row in rows.Properties())
            {
                if (row.Value.Type != JTokenType.Integer || !row.Name.StartsWith(SaveKeys.Prefix, StringComparison.Ordinal) ||
                    row.Name == SaveKeys.LastReceipt.Name)
                    throw new InvalidDataException("Invalid account progress.");
                values.Add(row.Name, (int)row.Value);
            }
            return ((int)body["rulesVersion"], Change(snapshot), values);
        }

        internal static EconomyReceipt Change(JObject body) =>
            body?["receipt"] is JObject receipt ? receipt.ToObject<EconomyReceipt>(Serializer) :
                throw new InvalidDataException("Missing economy receipt.");
    }
}
