using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Domains = Golfie.Contracts.EconomyResources;
using Sirenix.OdinInspector.Editor;

namespace Golfie.Editor.Economy
{
    internal sealed partial class EconomyConfigWindow
    {
        private const string EventFolder = "Assets/_Project/Cloud/Events";
        private const string ScheduleFormat = "yyyy-MM-dd HH:mm";
        private string[] _eventLabels;
        private string _editingDomain;
        private int _eventVersion;
        private EditableValue _eventDraft;
        private PropertyTree _eventTree;
        private Campaign[] _events = Array.Empty<Campaign>();
        private int _eventIndex, _variantIndex;
        private Campaign _event;
        private string _audiences, _starts, _ends;

        private sealed class Campaign
        {
            internal string Name, Source;
            internal JObject Rule;
            internal string Path => EventFolder + "/" + Name + ".ugo";
            internal JArray Variants => (JArray)Rule["Variants"];
            internal DateTimeOffset Start => DateTimeOffset.Parse((string)Rule["Scheduling"]["StartDate"], CultureInfo.InvariantCulture);
            internal DateTimeOffset End => DateTimeOffset.Parse((string)Rule["Scheduling"]["EndDate"], CultureInfo.InvariantCulture);
            internal string Period => Start.ToString("MMM d HH:mm") + " – " + End.ToString("MMM d HH:mm 'UTC'");

            internal static Campaign Load(string path)
            {
                string text = File.ReadAllText(path);
                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                var document = EconomyResources.ParseObject(text);
                if (document["Overrides"] is not JObject overrides || overrides.Count != 1 ||
                    overrides[name] is not JObject rule || rule["Variants"] is not JArray variants || variants.Count == 0)
                    throw new InvalidDataException(path + " must contain one named Game Override matching its filename.");
                return new Campaign { Name = name, Rule = rule, Source = text };
            }
        }

        private static JObject Overrides(JToken variant) => (JObject)variant["RemoteConfig"]["Entries"];

        private void FinishVariant()
        {
            if (_editingDomain == null) return;
            if (hasUnsavedChanges)
                Overrides(_event.Variants[_variantIndex])[_editingDomain] = EconomyResources.Payload(_eventDraft.Value, _eventVersion);
            _eventTree.Dispose();
            _eventTree = null;
            _eventDraft = null;
            _editingDomain = null;
        }

        private void EditVariant(string key)
        {
            FinishVariant();
            var value = (JObject)Overrides(_event.Variants[_variantIndex])[key];
            _eventDraft = new EditableValue { Value = Domains.Read(key, value) };
            _eventVersion = value.Value<int>("Version");
            _eventTree = PropertyTree.Create(_eventDraft, SerializationBackend.None);
            _editingDomain = key;
        }

        private void RefreshEvents(string savedName = null)
        {
            _events = Directory.Exists(EventFolder)
                ? Directory.EnumerateFiles(EventFolder, "*.ugo").OrderBy(path => path).Select(Campaign.Load).ToArray()
                : Array.Empty<Campaign>();
            _eventLabels = _events.Select(campaign => campaign.Name).Prepend("New Game Override").ToArray();
            SelectEvent(savedName == null ? Math.Clamp(_eventIndex, 0, _events.Length) : Array.IndexOf(_eventLabels, savedName, 1));
        }

        private void SelectEvent(int index)
        {
            FinishVariant();
            ClearPreview();
            _eventIndex = index;
            _variantIndex = 0;
            if (index == 0)
            {
                _event = new Campaign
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
                _starts = DateTime.UtcNow.Date.AddDays(1).ToString(ScheduleFormat, CultureInfo.InvariantCulture);
                _ends = DateTime.UtcNow.Date.AddDays(8).ToString(ScheduleFormat, CultureInfo.InvariantCulture);
            }
            else
            {
                var selected = _events[index - 1];
                _event = new Campaign { Name = selected.Name, Source = selected.Source, Rule = (JObject)selected.Rule.DeepClone() };
                _starts = selected.Start.UtcDateTime.ToString(ScheduleFormat, CultureInfo.InvariantCulture);
                _ends = selected.End.UtcDateTime.ToString(ScheduleFormat, CultureInfo.InvariantCulture);
            }
            _audiences = string.Join(", ", _event.Rule["Audience"]["Targets"].Values<string>());
        }

        private static JObject NewVariant() => new()
        {
            ["Weight"] = null,
            ["RemoteConfig"] = new JObject { ["Entries"] = new JObject() }
        };

        private void DrawEvents(Rect bounds)
        {
            using var page = Page(bounds, "Game Overrides");
            using (new EditorGUILayout.HorizontalScope())
            {
                int next = EditorGUILayout.Popup(_eventIndex, _eventLabels);
                if (next != _eventIndex && (!hasUnsavedChanges ||
                    EditorUtility.DisplayDialog("Discard event edits?", "Open another event without saving?", "Discard", "Cancel")))
                {
                    hasUnsavedChanges = false;
                    SelectEvent(next);
                }
                using (new EditorGUI.DisabledScope(!hasUnsavedChanges))
                    if (GUILayout.Button("Save", GUILayout.Width(74))) Run(SaveEvent);
                using (new EditorGUI.DisabledScope(hasUnsavedChanges || _eventIndex == 0))
                    if (GUILayout.Button(_publish == null ? "Deploy…" : "Verify & deploy…", GUILayout.Width(128))) DeployEvent();
            }
            GUILayout.Space(10);
            EditorGUI.BeginChangeCheck();
            using (new EditorGUI.DisabledScope(_eventIndex != 0))
                _event.Name = EditorGUILayout.TextField("Name", _event.Name);
            var rule = _event.Rule;
            rule["Description"] = EditorGUILayout.TextField("Description", (string)rule["Description"]);
            _starts = EditorGUILayout.TextField("Start UTC", _starts);
            _ends = EditorGUILayout.TextField("End UTC", _ends);
            EditorGUILayout.LabelField("Use yyyy-MM-dd HH:mm. Each changed domain gets its own scheduled expiry.", EditorStyles.wordWrappedMiniLabel);
            _audiences = EditorGUILayout.TextField("Audience names", _audiences);
            EditorGUILayout.LabelField("Comma separated. Leave blank to include all audiences.", EditorStyles.wordWrappedMiniLabel);
            rule["Condition"]["Value"] = EditorGUILayout.TextField("JEXL condition", (string)rule["Condition"]["Value"]);
            rule["Rollout"] = EditorGUILayout.IntSlider("Rollout (%)", (int)rule["Rollout"], 1, 100);
            GUILayout.Space(12);
            var variants = _event.Variants;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Variant " + (_variantIndex + 1) + " of " + variants.Count, EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(_variantIndex == 0))
                    if (GUILayout.Button("Previous", GUILayout.Width(68))) { FinishVariant(); _variantIndex--; }
                using (new EditorGUI.DisabledScope(_variantIndex == variants.Count - 1))
                    if (GUILayout.Button("Next", GUILayout.Width(56))) { FinishVariant(); _variantIndex++; }
                if (GUILayout.Button("Add", GUILayout.Width(52)))
                {
                    FinishVariant();
                    if (variants.Count == 1) variants[0]["Weight"] = 50;
                    variants.Add(NewVariant());
                    _variantIndex = variants.Count - 1;
                    hasUnsavedChanges = true;
                }
                using (new EditorGUI.DisabledScope(variants.Count < 2))
                    if (GUILayout.Button("Remove", GUILayout.Width(66)))
                    {
                        FinishVariant();
                        variants.RemoveAt(_variantIndex);
                        _variantIndex = 0;
                        hasUnsavedChanges = true;
                    }
            }
            var variant = variants[_variantIndex];
            if (variants.Count > 1)
                variant["Weight"] = EditorGUILayout.IntSlider("Weight (%)", variant.Value<int?>("Weight") ?? 50, 1, 100);
            var values = Overrides(variant);
            foreach (string key in _resourceKeys)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                bool enabled = values.ContainsKey(key);
                if (EditorGUILayout.ToggleLeft(ResourceTitle(key), enabled, GUILayout.Width(200)) != enabled)
                {
                    if (enabled)
                    {
                        if (_editingDomain == key) FinishVariant();
                        values.Remove(key);
                    }
                    else
                    {
                        var entry = _entries[key];
                        int last = _events.Append(_event).SelectMany(campaign => campaign.Variants)
                            .Select(item => Overrides(item)[key]?.Value<int>("Version") ?? 0).Append(entry.Version).Max();
                        var value = (JObject)entry.Value.DeepClone();
                        value["Version"] = checked(last + 1);
                        values[key] = value;
                        EditVariant(key);
                    }
                    hasUnsavedChanges = true;
                }
                if (enabled && _editingDomain != key && GUILayout.Button("Edit", GUILayout.Width(60))) EditVariant(key);
            }
            if (_editingDomain != null)
            {
                GUILayout.Space(12);
                EditorGUILayout.LabelField(ResourceTitle(_editingDomain), EditorStyles.boldLabel);
                _eventVersion = Math.Max(1, EditorGUILayout.IntField("Event version", _eventVersion));
                _eventTree.Draw(false);
            }
            if (EditorGUI.EndChangeCheck()) hasUnsavedChanges = true;
            GUILayout.Space(12);
            EditorGUILayout.HelpBox("Unity resolves priority per key. Review live audiences, overlapping schedules and priority in Game Overrides before deployment.", MessageType.Info);
            if (GUILayout.Button("Open Game Overrides", GUILayout.Width(175)))
                OpenDashboard("campaigns/overview");
            EditorGUILayout.EndScrollView();
        }

        private void SaveEvent()
        {
            if (!Regex.IsMatch(_event.Name, @"\A[A-Za-z0-9][A-Za-z0-9 _-]{0,63}\z"))
                throw new InvalidOperationException("Choose a name of up to 64 letters, numbers, spaces, underscores or hyphens.");
            FinishVariant();
            var start = ParseUtc(_starts);
            var end = ParseUtc(_ends);
            if (end <= start) throw new InvalidOperationException("The event must end after it starts.");
            var schedule = _event.Rule["Scheduling"];
            schedule["StartDate"] = start.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
            schedule["EndDate"] = end.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
            _event.Rule["Audience"]["Targets"] = new JArray(_audiences.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
            int totalWeight = 0;
            foreach (var variant in _event.Variants)
            {
                if (_event.Variants.Count == 1) variant["Weight"] = null;
                else totalWeight += variant.Value<int?>("Weight") ?? 0;
                var entries = Overrides(variant);
                if (entries.Count == 0) throw new InvalidOperationException("Choose at least one domain per variant.");
                foreach (var pair in entries)
                {
                    var value = (JObject)pair.Value;
                    value["EndsAt"] = end.ToUnixTimeSeconds();
                    if (value.Value<int>("Version") == _entries[pair.Key].Version)
                        throw new InvalidOperationException(pair.Key + " needs its own event version.");
                }
            }
            if (_event.Variants.Count > 1 && totalWeight != 100)
                throw new InvalidOperationException("Variant weights must add up to 100%.");
            var document = new JObject { ["Overrides"] = new JObject { [_event.Name] = _event.Rule } };
            string name = _event.Name;
            EconomyResources.WriteFile(Path.GetFullPath(_event.Path), document.ToString(Formatting.Indented) + "\n", _event.Source);
            AssetDatabase.ImportAsset(_event.Path, ImportAssetOptions.ForceSynchronousImport);
            hasUnsavedChanges = false;
            RefreshEvents(name);
            Message("Saved " + name + ". Select Deploy to review the schedule and retained versions.");

            static DateTimeOffset ParseUtc(string value) => DateTimeOffset.ParseExact(value, ScheduleFormat,
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
        }

        private static IEnumerable<JObject> EventVariants(Campaign campaign)
        {
            long expires = campaign.End.ToUnixTimeSeconds();
            foreach (var variant in campaign.Variants)
            {
                var entries = Overrides(variant);
                foreach (var pair in entries)
                    if (!Domains.IsActive(pair.Key) || pair.Value.Value<long?>("EndsAt") != expires)
                        throw new InvalidDataException(campaign.Name + " has an invalid domain or expiry for " + pair.Key + ".");
                yield return entries;
            }
        }

        private void DeployEvent() => RunAsync(async token =>
        {
            var selected = _events[_eventIndex - 1];
            if (selected.End <= DateTimeOffset.UtcNow) throw new InvalidOperationException("This override has ended.");

            var plan = _publish;
            var target = _target;
            bool recheck = plan != null;
            if (!recheck)
            {
                target = await EconomyResources.Target.CaptureAsync();
                var settings = await EconomyResources.FetchSettingsAsync(target, token);
                plan = EconomyResources.PlanPublish(EconomyResources.ReadAll(), EconomyResources.ReadRemoteConfig(settings), EventVariants(selected));
                if (plan.Writes.Keys.Any(Domains.IsActive))
                    throw new InvalidOperationException("Publish base domain changes in Deployment before deploying this event.");
                plan.SourceText.Add(selected.Path, selected.Source);
                if (plan.Writes.Count == 0)
                    await EconomyTemplates.VerifyAsync(target, settings, plan.Keys, token);
            }
            if (!ReviewEvent(selected, target, plan, recheck)) return;
            if (plan.Writes.Count > 0)
            {
                bool verified = recheck
                    ? await EconomyResources.VerifyPublicationAsync(plan, target, token)
                    : await EconomyResources.PublishAsync(plan, target, token);
                if (!verified)
                {
                    _publish = plan;
                    _target = target;
                    Message("Waiting for retained versions. Select Verify & deploy to recheck without rewriting them.", MessageType.Warning);
                    return;
                }
            }
            ClearPreview();
            if (selected.End <= DateTimeOffset.UtcNow) throw new InvalidOperationException("This override has ended.");
            await EconomyResources.DeployOverrideAsync(selected.Path, plan, target, token);
            Message("Deployed " + selected.Name + " in " + target.EnvironmentName + ".");
        });

        private bool ReviewEvent(Campaign selected, EconomyResources.Target target, EconomyResources.PublishPlan plan, bool recheck)
        {
            var domains = new HashSet<string>(StringComparer.Ordinal);
            var review = new List<string>
            {
                selected.Name + " in " + target.EnvironmentName,
                selected.Period + " · " + selected.Rule["Rollout"] + "% rollout",
                "Unity enables this override at priority 1000."
            };
            foreach (var variant in selected.Variants)
            {
                var versions = new List<string>();
                foreach (var pair in Overrides(variant))
                {
                    domains.Add(pair.Key);
                    versions.Add(ResourceTitle(pair.Key) + " v" + pair.Value["Version"]);
                }
                review.Add((variant.Value<int?>("Weight") ?? 100) + "% · " + string.Join(", ", versions));
            }
            if (plan.Writes.Count > 0)
                review.Add((recheck ? "Verify retained versions: " : "Retain before deployment: ") + string.Join(", ", plan.Writes.Keys));
            foreach (var other in _events)
                if (other != selected && other.Start < selected.End && other.End > selected.Start &&
                    other.Variants.Any(variant => Overrides(variant).Properties().Any(property => domains.Contains(property.Name))))
                    review.Add("Shared domains overlap with " + other.Name + ". Verify priority in Unity.");
            return EditorUtility.DisplayDialog("Deploy Game Override", string.Join("\n\n", review), "Deploy", "Cancel");
        }
    }
}
