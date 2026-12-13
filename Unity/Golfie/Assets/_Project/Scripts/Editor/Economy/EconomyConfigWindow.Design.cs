using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using UnityEditor;
using Newtonsoft.Json.Linq;
using Domains = Golfie.Contracts.EconomyResources;

namespace Golfie.Editor.Economy
{
    internal sealed partial class EconomyConfigWindow
    {
        private static readonly Color Accent = new(.32f, .76f, .64f);
        private readonly Dictionary<string, string> _contentIssues = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _grantDescriptions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ItemDefinition> _itemsBySku = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _itemSources = new(StringComparer.Ordinal);
        private readonly EconomyPreview _insights = new();
        private Dictionary<string, Item> _assets;
        private Dictionary<string, AddressableAssetEntry> _addressableEntries;
        private ReferenceChoices _itemChoices, _grantChoices;

        internal readonly struct ReferenceChoices
        {
            internal readonly string[] Keys;
            internal readonly GUIContent[] Labels;
            internal ReferenceChoices(string[] keys, GUIContent[] labels) { Keys = keys; Labels = labels; }
        }

        private static Workspace Group(string key)
        {
            Type type = Domains.TypeOf(key);
            if (type == typeof(ShopCatalogDefinition)) return Workspace.Shop;
            if (type == typeof(AbilityDefinition)) return Workspace.Abilities;
            if (type == typeof(CourseCatalogDefinition)) return Workspace.Courses;
            if (type == typeof(AdvertisingDefinition)) return Workspace.Advertising;
            return Workspace.Economy;
        }

        private static string ResourceTitle(string key)
        {
            string name = key.Substring("golfie_".Length).Replace('_', ' ');
            if (name.StartsWith("courses ", StringComparison.Ordinal)) name = name.Substring(8) + " courses";
            if (name.StartsWith("shop ", StringComparison.Ordinal)) name = name.Substring(5);
            if (name.StartsWith("ability ", StringComparison.Ordinal)) name = name.Substring(8);
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name);
        }

        internal ReferenceChoices Items => _itemChoices;
        internal ReferenceChoices GrantTargets => _grantChoices;
        internal IReadOnlyDictionary<string, AddressableAssetEntry> AddressableEntries =>
            _addressableEntries ??= EconomyResources.AddressableKeys(AddressableAssetSettingsDefaultObject.Settings);
        internal string GrantsFor(string sku) => sku != null && _grantDescriptions.TryGetValue(sku, out string value) ? value : "Missing item definition";

        internal Item NativeItem(string sku)
        {
            _assets ??= EconomyResources.NativeItems();
            return sku != null && _assets.TryGetValue(sku, out var found) ? found : null;
        }

        internal UnityEngine.Object PreviewFor(string sku)
        {
            var item = NativeItem(sku);
            if (item && item.Preview) return item.Preview;
            return item is Skin skin && skin.Visual != null && skin.Visual.editorAsset != null ? skin.Visual.editorAsset : item;
        }

        private void OnProjectChange()
        {
            _assets = null;
            _addressableEntries = null;
            Run(RefreshDesignPreview);
            Repaint();
        }

        private void RefreshDesignPreview()
        {
            if (_draft == null) return;
            _insights.Refresh(_draft.Value);
            _grantDescriptions.Clear();
            _contentIssues.Clear();
            _itemsBySku.Clear();
            _itemSources.Clear();
            if (_draft.Value is not ShopCatalogDefinition selected) return;
            Include(selected, _selected);
            foreach (string key in _resourceKeys)
                if (key != _selected && Domains.TypeOf(key) == typeof(ShopCatalogDefinition) &&
                    _entries.TryGetValue(key, out var entry))
                {
                    var catalog = (ShopCatalogDefinition)EconomyResources.ReadValue(entry);
                    if (catalog.Id != selected.Id) Include(catalog, key);
                }
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            foreach (string sku in _itemsBySku.Keys)
            {
                string issue = EconomyResources.ContentIssue(NativeItem(sku), settings);
                if (issue != null) _contentIssues[sku] = issue;
            }
            var grantTargets = _itemsBySku.Keys.ToDictionary(sku => SaveKeys.ItemCount(sku).Name, sku => sku, StringComparer.Ordinal);
            foreach (var item in _itemsBySku.Values)
                foreach (var grant in item.Grants ?? Array.Empty<GrantDefinition>())
                {
                    if (grant.Key?.StartsWith("item_", StringComparison.Ordinal) != true) continue;
                    if (!grantTargets.TryGetValue(grant.Key, out string target))
                        _contentIssues.TryAdd(item.USku, "Inventory grant " + grant.Key + " has no item definition");
                    else if (_contentIssues.TryGetValue(target, out string issue))
                        _contentIssues.TryAdd(item.USku, "Grant " + target + ": " + issue);
                }
            string[] keys = _itemsBySku.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray();
            _itemChoices = new ReferenceChoices(keys, keys.Select(key => new GUIContent(NativeItem(key)?.DisplayName ?? key, key)).ToArray());
            var grantKeys = new string[keys.Length + 2];
            var grantLabels = new GUIContent[grantKeys.Length];
            grantKeys[0] = SaveKeys.Coins.Name;
            grantKeys[1] = SaveKeys.Diamonds.Name;
            grantLabels[0] = new GUIContent("Coins", grantKeys[0]);
            grantLabels[1] = new GUIContent("Diamonds", grantKeys[1]);
            for (int i = 0; i < keys.Length; i++)
            {
                grantKeys[i + 2] = SaveKeys.ItemCount(keys[i]).Name;
                grantLabels[i + 2] = new GUIContent("Items/" + _itemChoices.Labels[i].text, keys[i] + "\n" + grantKeys[i + 2]);
            }
            _grantChoices = new ReferenceChoices(grantKeys, grantLabels);
            foreach (var item in _itemsBySku.Values)
                _grantDescriptions[item.USku] = string.Join(" + ", (item.Grants ?? Array.Empty<GrantDefinition>())
                    .Select(grant => grant.Amount.ToString("N0") + " " + GrantName(grant.Key, grantTargets)));
            RebuildCatalogCards();

            void Include(ShopCatalogDefinition catalog, string source)
            {
                foreach (var item in catalog.Items ?? Array.Empty<ItemDefinition>())
                    if (item != null && !string.IsNullOrWhiteSpace(item.USku) && _itemsBySku.TryAdd(item.USku, item))
                        _itemSources[item.USku] = source;
            }
        }

        private string GrantName(string key, IReadOnlyDictionary<string, string> targets)
        {
            if (key == SaveKeys.Coins.Name) return "Coins";
            if (key == SaveKeys.Diamonds.Name) return "Diamonds";
            return key != null && targets.TryGetValue(key, out string sku)
                ? NativeItem(sku)?.DisplayName ?? sku
                : key ?? "Missing key";
        }

        private readonly EconomyPreview _baseline = new(), _experiment = new();
        private string[] _insightLabels;
        private readonly List<(string Label, JObject Value)> _experiments = new();
        private int _insightIndex, _experimentIndex;
        private object _baselineValue, _experimentValue;
        private string[] _differences;

        private void RefreshComparison()
        {
            _insightLabels = _resourceKeys.Select(ResourceTitle).ToArray();
            _insightIndex = Math.Clamp(_insightIndex, 0, _resourceKeys.Length - 1);
            string key = _resourceKeys[_insightIndex];
            _experiments.Clear();
            var entry = _entries[key];
            _baselineValue = EconomyResources.ReadValue(entry);
            _baseline.Refresh(_baselineValue);
            if (hasUnsavedChanges && _selected == key)
                _experiments.Add(("Unsaved edits", EconomyResources.Payload(_draft.Value, _version)));
            foreach (var campaign in _events)
                for (int i = 0; i < campaign.Variants.Count; i++)
                    if (Overrides(campaign.Variants[i])[key] is JObject candidate)
                        _experiments.Add((campaign.Name + " / Variant " + (i + 1), candidate));
            _experimentIndex = 0;
            if (_experiments.Count > 0) RefreshExperiment();
        }

        private void RefreshExperiment()
        {
            string key = _resourceKeys[_insightIndex];
            var changed = _experiments[_experimentIndex].Value;
            _experimentValue = Domains.Read(key, changed);
            _experiment.Refresh(_experimentValue);
            var current = _entries[key].Value;
            var differences = new List<string>();
            Compare(current, changed, "");
            _differences = differences.ToArray();

            void Compare(JToken before, JToken after, string path)
            {
                if (before is JObject left && after is JObject right)
                {
                    foreach (var pair in left) Compare(pair.Value, right[pair.Key], path.Length == 0 ? pair.Key : path + "." + pair.Key);
                }
                else if (before is JArray first && after is JArray second)
                {
                    for (int i = 0; i < Math.Max(first.Count, second.Count); i++)
                        Compare(i < first.Count ? first[i] : null, i < second.Count ? second[i] : null, path + "[" + i + "]");
                }
                else if (!JToken.DeepEquals(before, after))
                    differences.Add(path + "    " + (before == null ? "Added" : after == null ? "Removed" : before + " → " + after));
            }
        }

        private void DrawComparison(Rect bounds)
        {
            using var page = Page(bounds, "Compare versions");
            int baseline = EditorGUILayout.Popup("Base domain", _insightIndex, _insightLabels);
            if (baseline != _insightIndex)
            {
                _insightIndex = baseline;
                RefreshComparison();
            }
            if (_experiments.Count == 0)
            {
                _baseline.Draw(_baselineValue, bounds.width - 32);
                EditorGUILayout.HelpBox("No variants for this domain. Compare a draft or create a Game Override in Events.", MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }
            int experiment = EditorGUILayout.Popup("Candidate", _experimentIndex, _experiments.Select(item => item.Label).ToArray());
            if (experiment != _experimentIndex)
            {
                _experimentIndex = experiment;
                RefreshExperiment();
            }
            GUILayout.Space(14);
            if (bounds.width > 850)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                float width = (bounds.width - 56) / 2;
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(width))) _baseline.Draw(_baselineValue, width);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(width))) _experiment.Draw(_experimentValue, width);
            }
            else _experiment.Draw(_experimentValue, bounds.width - 32);
            EditorGUILayout.LabelField(_differences.Length == 0 ? "No changes" : "Changed settings", EditorStyles.boldLabel);
            foreach (string item in _differences) EditorGUILayout.LabelField(item, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }
    }
}
