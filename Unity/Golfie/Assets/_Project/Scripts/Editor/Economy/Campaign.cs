using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Domains = Golfie.Contracts.EconomyResources;

namespace Golfie.Editor.Economy
{
    internal sealed class Campaign
    {
        internal const string Folder = "Assets/_Project/Cloud/Events";
        internal string Name, Source;
        internal JObject Rule;
        internal string Path => Folder + "/" + Name + ".ugo";
        internal JArray Variants => (JArray)Rule["Variants"];
        internal DateTimeOffset Start, End;
        internal string Period;

        internal static Campaign Create() => new()
        {
            Name = "",
            Rule = new JObject
            {
                ["Description"] = "", ["Rollout"] = 100,
                ["Audience"] = new JObject { ["Targets"] = new JArray() },
                ["Condition"] = new JObject { ["Value"] = "true" },
                ["Variants"] = new JArray(NewVariant()),
                ["Scheduling"] = new JObject()
            }
        };

        internal static JObject NewVariant() => new()
        {
            ["Weight"] = null,
            ["RemoteConfig"] = new JObject { ["Entries"] = new JObject() }
        };

        private void SetPeriod(DateTimeOffset start, DateTimeOffset end)
        {
            Start = start;
            End = end;
            Period = start.ToString("MMM d HH:mm") + " – " + end.ToString("MMM d HH:mm 'UTC'");
        }

        internal static JObject Overrides(JToken variant) => (JObject)variant["RemoteConfig"]["Entries"];

        private static JObject BoundSetting(string key, JObject value, string schemaId)
        {
            if (string.IsNullOrWhiteSpace(schemaId))
                throw new InvalidDataException("A verified Remote Config Template is required for " + key + ".");
            return new JObject { ["key"] = key, ["type"] = "json", ["schemaId"] = schemaId, ["value"] = value };
        }

        internal JArray Audience(PublishedCampaign previous)
        {
            var targets = (JArray)Rule["Audience"]["Targets"];
            // Unity evaluates JEXL without an audience filter. "All" is an editor choice, not an audience ID.
            if (targets.Count == 0) return previous?.Audience ?? targets;
            if (targets.Count == 1 && targets[0].Value<string>() == "All") return new JArray();
            foreach (string target in targets.Values<string>())
                if (!Guid.TryParse(target, out _))
                    throw new InvalidDataException("Use Unity audience IDs, All, or leave blank to preserve Dashboard targeting.");
            return targets;
        }

        internal JObject Payload(string environmentId, PublishedCampaign previous, IReadOnlyDictionary<string, string> bindings)
        {
            var variants = new JArray();
            foreach (var draft in Variants)
            {
                var settings = new JArray();
                foreach (var pair in Overrides(draft))
                    settings.Add(BoundSetting(pair.Key, (JObject)pair.Value, bindings[pair.Key]));
                variants.Add(new JObject
                {
                    ["name"] = previous?.VariantName(variants.Count) ?? "Variant " + (variants.Count + 1),
                    ["weight"] = draft.Value<int?>("Weight") ?? 100,
                    ["content"] = new JArray(new JObject { ["type"] = "settings", ["values"] = settings })
                });
            }
            var payload = new JObject
            {
                ["environmentId"] = environmentId, ["name"] = Name, ["description"] = Rule["Description"],
                ["enabled"] = true, ["priority"] = previous?.Priority ?? 1000, ["rolloutPercentage"] = Rule["Rollout"],
                ["condition"] = Rule["Condition"]["Value"], ["audience"] = Audience(previous),
                ["startDate"] = Utc(Start), ["endDate"] = Utc(End), ["variants"] = variants
            };
            if (previous?.Kpi != null) payload["kpi"] = previous.Kpi;
            return payload;

            static string Utc(DateTimeOffset date) =>
                date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }

        internal static bool Matches(JObject expected, JObject saved)
        {
            foreach (string field in new[] { "name", "environmentId", "enabled", "priority", "rolloutPercentage", "condition" })
                if (!JToken.DeepEquals(expected[field], saved[field])) return false;
            foreach (string field in new[] { "startDate", "endDate" })
                if (saved.Value<string>(field) is not string value ||
                    !DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var date) ||
                    date != DateTimeOffset.Parse(expected.Value<string>(field), CultureInfo.InvariantCulture)) return false;
            if (saved["audience"] is not JArray audience ||
                !new HashSet<string>(expected["audience"].Values<string>()).SetEquals(audience.Values<string>())) return false;
            if (saved["variants"] is not JArray variants || variants.Count != ((JArray)expected["variants"]).Count) return false;
            var byName = variants.ToDictionary(item => item.Value<string>("name"), StringComparer.Ordinal);
            foreach (var variant in expected["variants"])
            {
                if (!byName.TryGetValue(variant.Value<string>("name"), out var stored) ||
                    !JToken.DeepEquals(variant["weight"], stored["weight"]) ||
                    stored["content"] is not JArray content || content.Count != 1 ||
                    content[0].Value<string>("type") != "settings" || content[0]["values"] is not JArray values) return false;
                var settings = values.ToDictionary(item => item.Value<string>("key"), StringComparer.Ordinal);
                foreach (var setting in variant["content"][0]["values"])
                {
                    string key = setting.Value<string>("key");
                    if (!settings.Remove(key, out var actual) || actual.Value<string>("type") != "json" ||
                        actual.Value<string>("schemaId") != setting.Value<string>("schemaId") ||
                        !EconomyResources.SameValue(key, (JObject)setting["value"], actual["value"])) return false;
                }
                if (settings.Count != 0) return false;
            }
            return true;
        }

        internal void Save(DateTimeOffset start, DateTimeOffset end, string audiences,
            IReadOnlyDictionary<string, RemoteConfigSource> domains)
        {
            if (!Regex.IsMatch(Name, @"\A[A-Za-z0-9][A-Za-z0-9 _-]{0,63}\z"))
                throw new InvalidOperationException("Choose a name of up to 64 letters, numbers, spaces, underscores or hyphens.");
            if (end <= start) throw new InvalidOperationException("The event must end after it starts.");
            var schedule = Rule["Scheduling"];
            schedule["StartDate"] = start.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
            schedule["EndDate"] = end.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
            Rule["Audience"]["Targets"] = new JArray(audiences.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
            int totalWeight = 0;
            foreach (var variant in Variants)
            {
                if (Variants.Count == 1) variant["Weight"] = null;
                else totalWeight += variant.Value<int?>("Weight") ?? 0;
                var entries = Overrides(variant);
                if (entries.Count == 0) throw new InvalidOperationException("Choose at least one domain per variant.");
                foreach (var pair in entries)
                {
                    var value = (JObject)pair.Value;
                    value["EndsAt"] = end.ToUnixTimeSeconds();
                    if (value.Value<int>("Version") == domains[pair.Key].Version)
                        throw new InvalidOperationException(pair.Key + " needs its own event version.");
                }
            }
            if (Variants.Count > 1 && totalWeight != 100)
                throw new InvalidOperationException("Variant weights must add up to 100%.");
            var document = new JObject { ["Overrides"] = new JObject { [Name] = Rule } };
            string source = document.ToString(Formatting.Indented) + "\n";
            EconomyResources.WriteFile(System.IO.Path.GetFullPath(Path), source, Source);
            Source = source;
            SetPeriod(start, end);
        }

        internal IEnumerable<JObject> EventVariants()
        {
            long expires = End.ToUnixTimeSeconds();
            foreach (var variant in Variants)
            {
                var entries = Overrides(variant);
                foreach (var pair in entries)
                    if (!Domains.IsActive(pair.Key) || pair.Value.Value<long?>("EndsAt") != expires)
                        throw new InvalidDataException(Name + " has an invalid domain or expiry for " + pair.Key + ".");
                yield return entries;
            }
        }

        internal static Campaign Load(string path)
        {
            string text = File.ReadAllText(path);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            var document = EconomyResources.ParseObject(text);
            if (document["Overrides"] is not JObject overrides || overrides.Count != 1 ||
                overrides[name] is not JObject rule || rule["Variants"] is not JArray variants || variants.Count == 0)
                throw new InvalidDataException(path + " must contain one named Game Override matching its filename.");
            var campaign = new Campaign { Name = name, Rule = rule, Source = text };
            campaign.SetPeriod(Date("StartDate"), Date("EndDate"));
            return campaign;

            DateTimeOffset Date(string field) => DateTimeOffset.Parse(rule["Scheduling"].Value<string>(field),
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        }
    }

    // Unlike a local .ugo draft, a deployed campaign may be disabled or have an open schedule.
    internal sealed class PublishedCampaign
    {
        internal readonly string Name;
        internal readonly string Summary;
        internal readonly string Id;
        internal readonly int Priority;
        internal readonly JArray Audience, Kpi;
        private readonly JArray _variants;
        private readonly bool _enabled;
        private readonly DateTimeOffset? _start, _end;
        private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
        private readonly bool _otherContent;

        internal PublishedCampaign(JToken campaign)
        {
            Name = campaign.Value<string>("name");
            Id = campaign.Value<string>("id");
            Priority = campaign.Value<int>("priority");
            Audience = campaign["audience"] as JArray;
            Kpi = campaign["kpi"] as JArray;
            _variants = (JArray)campaign["variants"];
            _enabled = campaign.Value<bool>("enabled");
            _start = Date("startDate");
            _end = Date("endDate");
            var now = DateTimeOffset.UtcNow;
            string state = !_enabled ? "Disabled" : _end <= now ? "Ended" : _start > now ? "Scheduled" : "Active";
            Summary = $"{state} · Priority {Priority} · {_start?.ToString("MMM d HH:mm") ?? "Open"} – {_end?.ToString("MMM d HH:mm") ?? "Open"} UTC";
            foreach (var variant in _variants)
                foreach (var content in variant["content"])
                {
                    if (content.Value<string>("type") != "settings")
                    {
                        _otherContent = true;
                        continue;
                    }
                    foreach (var setting in content["values"])
                    {
                        string key = setting.Value<string>("key");
                        if (Domains.IsActive(key)) _keys.Add(key);
                        else _otherContent = true;
                    }
                }

            DateTimeOffset? Date(string field) => campaign.Value<string>(field) is string date
                ? DateTimeOffset.Parse(date, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal)
                : null;
        }

        internal string VariantName(int index) => index < _variants.Count ? _variants[index].Value<string>("name") : null;

        internal bool ActiveAt(DateTimeOffset instant) =>
            _enabled && !(_start > instant || _end <= instant);

        internal string Conflict(string name, DateTimeOffset start, DateTimeOffset end, HashSet<string> domains, int priority = 1000)
        {
            if (Name == name)
            {
                if (_otherContent)
                    throw new InvalidOperationException(Name + " also manages content outside Golfie. Choose a different campaign name.");
                return "Replace the existing " + (_enabled ? "enabled" : "disabled") +
                    " override and enable it at its existing priority " + Priority + ".";
            }
            if (!_enabled || _start >= end || _end <= start) return null;
            string shared = string.Join(", ", _keys.Where(domains.Contains).Select(AuthoringDomain.Title));
            if (shared.Length == 0) return null;
            return Name + " also targets " + shared + " at priority " + Priority + ". " +
                (Priority < priority ? "It takes precedence for shared players." :
                Priority > priority ? "Your override takes precedence for shared players." :
                "For shared players, the earlier created override wins.");
        }
    }
}
