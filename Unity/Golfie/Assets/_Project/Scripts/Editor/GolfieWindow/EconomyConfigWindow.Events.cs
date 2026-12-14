using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using static Golfie.Editor.Economy.Campaign;
using Domains = Golfie.Contracts.EconomyResources;
using Sirenix.OdinInspector.Editor;

namespace Golfie.Editor.Economy
{
    internal sealed partial class EconomyConfigWindow
    {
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
            _eventDraft = new EditableValue { References = _references, Value = Domains.Read(key, value) };
            _eventVersion = value.Value<int>("Version");
            _eventTree = PropertyTree.Create(_eventDraft, SerializationBackend.None);
            _editingDomain = key;
            if (AuthoringDomain.For(key).Page is Workspace.Shop or Workspace.Courses) RefreshDesignPreview();
        }

        private void RefreshEvents()
        {
            _events = Directory.Exists(EconomyResources.EventFolder)
                ? Directory.EnumerateFiles(EconomyResources.EventFolder, "*.ugo").OrderBy(path => path).Select(Campaign.Load).ToArray()
                : Array.Empty<Campaign>();
            RefreshEventLabels();
            SelectEvent(Math.Clamp(_eventIndex, 0, _events.Length));
        }

        private void RefreshEventLabels() =>
            _eventLabels = _events.Select(campaign => campaign.Name).Prepend("New Game Override").ToArray();

        private void SelectEvent(int index)
        {
            FinishVariant();
            ClearPreview();
            _eventIndex = index;
            _variantIndex = 0;
            if (index == 0)
            {
                _event = Campaign.Create();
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
            string description = EditorGUILayout.TextField("Description", (string)rule["Description"]);
            _starts = EditorGUILayout.TextField("Start UTC", _starts);
            _ends = EditorGUILayout.TextField("End UTC", _ends);
            EditorGUILayout.LabelField("Use yyyy-MM-dd HH:mm. Each changed domain gets its own scheduled expiry.", EditorStyles.wordWrappedMiniLabel);
            _audiences = EditorGUILayout.TextField("Audience IDs", _audiences);
            EditorGUILayout.LabelField("Separate audience IDs with commas. All clears the audience filter. Leave blank to keep existing targeting.", EditorStyles.wordWrappedMiniLabel);
            string condition = EditorGUILayout.TextField("JEXL condition", (string)rule["Condition"]["Value"]);
            EditorGUILayout.LabelField("Use true for everyone in the rollout or match user.customUserId to a Unity Authentication player ID.", EditorStyles.wordWrappedMiniLabel);
            int rollout = EditorGUILayout.IntSlider("Rollout (%)", (int)rule["Rollout"], 1, 100);
            if (EditorGUI.EndChangeCheck())
            {
                rule["Description"] = description;
                rule["Condition"]["Value"] = condition;
                rule["Rollout"] = rollout;
                hasUnsavedChanges = true;
            }
            EditorGUI.BeginChangeCheck();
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
            {
                int? weight = variant.Value<int?>("Weight");
                int next = EditorGUILayout.IntSlider("Weight (%)", weight ?? 50, 1, 100);
                if (weight != next) variant["Weight"] = next;
            }
            var values = Overrides(variant);
            foreach (string key in _resourceKeys)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                bool enabled = values.ContainsKey(key);
                if (EditorGUILayout.ToggleLeft(_entries[key].Title, enabled, GUILayout.Width(200)) != enabled)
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
                EditorGUILayout.LabelField(_entries[_editingDomain].Title, EditorStyles.boldLabel);
                _eventVersion = Math.Max(1, EditorGUILayout.IntField("Event version", _eventVersion));
                _eventTree.Draw(false);
            }
            if (EditorGUI.EndChangeCheck())
            {
                hasUnsavedChanges = true;
                if (_editingDomain != null && AuthoringDomain.For(_editingDomain).Page == Workspace.Shop) RefreshDesignPreview();
            }
            GUILayout.Space(12);
            EditorGUILayout.HelpBox("Save keeps this draft local. Deploy verifies Template bindings and keeps the existing priority. Manage audience names and priorities in Unity Game Overrides.", MessageType.Info);
            if (GUILayout.Button("Open Game Overrides", GUILayout.Width(175)))
                OpenDashboard("campaigns/overview");
            EditorGUILayout.EndScrollView();
        }

        private void SaveEvent()
        {
            FinishVariant();
            _event.Save(ParseUtc(_starts), ParseUtc(_ends), _audiences, _entries);
            AssetDatabase.ImportAsset(_event.Path, ImportAssetOptions.ForceSynchronousImport);
            hasUnsavedChanges = false;
            if (_eventIndex == 0)
            {
                _events = _events.Append(_event).OrderBy(item => item.Name).ToArray();
                RefreshEventLabels();
                _eventIndex = Array.IndexOf(_events, _event) + 1;
            }
            else _events[_eventIndex - 1] = _event;
            SelectEvent(_eventIndex);
            Message("Saved " + _event.Name + ". Select Deploy to review the schedule and retained versions.");

            static DateTimeOffset ParseUtc(string value) => DateTimeOffset.ParseExact(value, ScheduleFormat,
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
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
                plan = await EconomyPublication.PlanEventAsync(selected, target, token);
            }
            ReadCampaigns(await EconomyResources.FetchCampaignsAsync(target, token));
            if (!ReviewEvent(selected, target, plan, recheck, out var previous)) return;
            if (plan.ChangesShop) await ReviewListingsAsync(plan, target, token);
            if (plan.Writes.Count > 0)
            {
                bool verified = await EconomyPublication.ApplyAsync(plan, target, recheck, token);
                if (!verified)
                {
                    _publish = plan;
                    _target = target;
                    Message("Waiting for retained versions. Select Verify & deploy to recheck without rewriting them.", MessageType.Warning);
                    return;
                }
            }
            ClearPreview();
            InvalidatePublication();
            await EconomyPublication.DeployEventAsync(selected, previous, plan, target, token);
            Message("Deployed " + selected.Name + " in " + target.EnvironmentName + ".");
        });

        private bool ReviewEvent(Campaign selected, EconomyResources.Target target, EconomyResources.PublishPlan plan,
            bool recheck, out PublishedCampaign previous)
        {
            previous = _publishedCampaigns.SingleOrDefault(item => item.Name == selected.Name);
            int priority = previous?.Priority ?? 1000;
            var audiences = selected.Audience(previous);
            var domains = new HashSet<string>(StringComparer.Ordinal);
            var review = new List<string>
            {
                selected.Name + " in " + target.EnvironmentName,
                selected.Period + " · " + selected.Rule["Rollout"] + "% rollout",
                "Audience · " + (audiences.Count == 0 ? "All players" : string.Join(", ", audiences.Values<string>())) +
                    "\nCondition · " + selected.Rule["Condition"]["Value"],
                "Enable this override at priority " + priority + "."
            };
            foreach (var variant in selected.Variants)
            {
                var versions = new List<string>();
                foreach (var pair in Overrides(variant))
                {
                    domains.Add(pair.Key);
                    versions.Add(AuthoringDomain.Title(pair.Key) + " v" + pair.Value["Version"]);
                }
                review.Add((variant.Value<int?>("Weight") ?? 100) + "% · " + string.Join(", ", versions));
            }
            if (plan.Writes.Count > 0)
                review.Add((recheck ? "Verify retained versions: " : "Retain before deployment: ") + string.Join(", ", plan.Writes.Keys));
            bool conflict = false;
            foreach (var other in _publishedCampaigns)
            {
                string warning = other.Conflict(selected.Name, selected.Start, selected.End, domains, priority);
                if (warning == null) continue;
                conflict = true;
                review.Add(warning);
            }
            return EditorUtility.DisplayDialog(conflict ? "Review live Game Overrides" : "Deploy Game Override",
                string.Join("\n\n", review), conflict ? "Accept and deploy" : "Deploy", "Cancel");
        }
    }
}
