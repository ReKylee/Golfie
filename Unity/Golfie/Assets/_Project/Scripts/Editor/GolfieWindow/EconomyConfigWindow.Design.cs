using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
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
        private readonly EconomyReferences _references = new();

        private string GrantsFor(string sku) =>
            sku != null && _grantDescriptions.TryGetValue(sku, out string value) ? value : "Missing item definition";

        private Item NativeItem(string sku)
        {
            _assets ??= EconomyResources.NativeItems();
            return sku != null && _assets.TryGetValue(sku, out var found) ? found : null;
        }

        private UnityEngine.Object PreviewFor(string sku)
        {
            var item = NativeItem(sku);
            if (item && item.Preview) return item.Preview;
            return item is Skin skin && skin.Visual != null && skin.Visual.editorAsset != null ? skin.Visual.editorAsset : item;
        }

        private void OnProjectChange()
        {
            _assets = null;
            _references.InvalidateAddresses();
            Run(RefreshDesignPreview);
            Repaint();
        }

        private void RefreshDesignPreview()
        {
            if ((_eventDraft ?? _draft)?.Value is CourseCatalogDefinition)
            {
                const string key = Domains.ActivePrefix + "wins";
                var wins = _eventDraft == null ? null : Campaign.Overrides(_event.Variants[_variantIndex])[key];
                _references.SetStickerSlots((wins ?? _entries[key].Value).Value<int>(nameof(WinDefinition.StickerSlots)));
            }
            if (_eventDraft?.Value is ShopCatalogDefinition variant)
            {
                RefreshCatalogReferences(variant, _editingDomain, Campaign.Overrides(_event.Variants[_variantIndex]));
                return;
            }
            if (_draft == null) return;
            _insights.Refresh(_draft.Value);
            _grantDescriptions.Clear();
            _contentIssues.Clear();
            if (_draft.Value is not ShopCatalogDefinition selected) return;
            RefreshCatalogReferences(selected, _selected);
            var addresses = _references.AddressableEntries;
            foreach (string sku in _itemsBySku.Keys)
            {
                string issue = EconomyResources.ContentIssue(NativeItem(sku), addresses);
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
            foreach (var item in _itemsBySku.Values)
                _grantDescriptions[item.USku] = string.Join(" + ", (item.Grants ?? Array.Empty<GrantDefinition>())
                    .Select(grant => grant.Amount.ToString("N0") + " " + GrantName(grant.Key, grantTargets)));
            RebuildCatalogCards();
        }

        private void RefreshCatalogReferences(ShopCatalogDefinition selected, string selectedKey, JObject variant = null)
        {
            _itemsBySku.Clear();
            _itemSources.Clear();
            Include(selected, selectedKey);
            foreach (string key in _resourceKeys)
                if (key != selectedKey && Domains.TypeOf(key) == typeof(ShopCatalogDefinition) &&
                    _entries.TryGetValue(key, out var entry))
                {
                    var catalog = (ShopCatalogDefinition)Domains.Read(key, (JObject)variant?[key] ?? entry.Value);
                    if (catalog.Id != selected.Id) Include(catalog, key);
                }
            string[] keys = _itemsBySku.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray();
            _references.Items = new ReferenceChoices(keys, keys.Select(key => new GUIContent(NativeItem(key)?.DisplayName ?? key, key)).ToArray());
            var grantKeys = new string[keys.Length + 2];
            var grantLabels = new GUIContent[grantKeys.Length];
            grantKeys[0] = SaveKeys.Coins.Name;
            grantKeys[1] = SaveKeys.Diamonds.Name;
            grantLabels[0] = new GUIContent("Coins", grantKeys[0]);
            grantLabels[1] = new GUIContent("Diamonds", grantKeys[1]);
            for (int i = 0; i < keys.Length; i++)
            {
                grantKeys[i + 2] = SaveKeys.ItemCount(keys[i]).Name;
                grantLabels[i + 2] = new GUIContent("Items/" + _references.Items.Labels[i].text, keys[i] + "\n" + grantKeys[i + 2]);
            }
            _references.GrantTargets = new ReferenceChoices(grantKeys, grantLabels);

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
        private string[] _insightLabels, _experimentLabels;
        private readonly List<(string Label, JObject Value)> _experiments = new();
        private int _insightIndex, _experimentIndex;
        private object _baselineValue, _experimentValue;
        private string[] _differences;

        private void RefreshComparison()
        {
            _insightLabels = _resourceKeys.Select(key => _entries[key].Title).ToArray();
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
                    if (Campaign.Overrides(campaign.Variants[i])[key] is JObject candidate)
                        _experiments.Add((campaign.Name + " / Variant " + (i + 1), candidate));
            _experimentLabels = _experiments.Select(item => item.Label).ToArray();
            _experimentIndex = 0;
            if (_experiments.Count > 0) RefreshExperiment();
        }

        private void RefreshExperiment()
        {
            string key = _resourceKeys[_insightIndex];
            var changed = _experiments[_experimentIndex].Value;
            _experimentValue = Domains.Read(key, changed);
            _experiment.Refresh(_experimentValue);
            _differences = EconomyResources.Differences(_entries[key].Value, changed);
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
                _baseline.Draw(_baselineValue);
                EditorGUILayout.HelpBox("No variants for this domain. Compare a draft or create a Game Override in Events.", MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }
            int experiment = EditorGUILayout.Popup("Candidate", _experimentIndex, _experimentLabels);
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
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(width))) _baseline.Draw(_baselineValue);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(width))) _experiment.Draw(_experimentValue);
            }
            else _experiment.Draw(_experimentValue);
            EditorGUILayout.LabelField(_differences.Length == 0 ? "No changes" : "Changed settings", EditorStyles.boldLabel);
            foreach (string item in _differences) EditorGUILayout.LabelField(item, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }
    }
}
