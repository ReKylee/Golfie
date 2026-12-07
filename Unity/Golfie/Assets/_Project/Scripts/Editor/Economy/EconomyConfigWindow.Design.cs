using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

namespace Golfie.Editor.Economy
{
    internal sealed partial class EconomyConfigWindow
    {
        private static readonly string[] GroupNames = { "Catalogs", "Progression", "Rewards", "Club", "During a hole", "Courses", "Versions", "Environment" };
        private static readonly Color Accent = new(.32f, .76f, .64f);
        private readonly Dictionary<Type, ReferenceChoices> _resourceChoices = new();
        private readonly Dictionary<string, string> _contentIssues = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _grantDescriptions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ItemDefinition> _itemsBySku = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _itemSources = new(StringComparer.Ordinal);
        private readonly EconomyPreview _insights = new();
        private Dictionary<string, Item> _assets;
        private ReferenceChoices _itemChoices, _grantChoices;

        internal readonly struct ReferenceChoices
        {
            internal readonly string[] Keys;
            internal readonly GUIContent[] Labels;
            internal ReferenceChoices(string[] keys, GUIContent[] labels) { Keys = keys; Labels = labels; }
        }

        private static int ResourceGroup(string key)
        {
            Type type = EconomyResources.ValueType(key);
            if (type == typeof(CatalogDefinition)) return 0;
            if (type == typeof(ProgressionDefinition)) return 1;
            if (type == typeof(WinDefinition) || type == typeof(RewardDefinition[])) return 2;
            if (type == typeof(ClubDefinition)) return 3;
            if (type == typeof(AbilityDefinition) || type == typeof(ContinueDefinition)) return 4;
            if (type == typeof(CourseCatalogDefinition)) return 5;
            return type == typeof(EconomyManifest) ? 6 : 7;
        }

        private static string ResourceTitle(string key)
        {
            if (key == SaveKeys.ConfigKey) return "Active version";
            if (key == EconomyResources.IntegrityKey) return "App integrity";
            int suffix = key.LastIndexOf("_v", StringComparison.Ordinal);
            string name = key.Substring(7, suffix - 7).Replace('_', ' ');
            if (name.StartsWith("courses ", StringComparison.Ordinal)) name = name.Substring(8) + " courses";
            if (name.StartsWith("catalog ", StringComparison.Ordinal)) name = name.Substring(8);
            if (name.StartsWith("ability ", StringComparison.Ordinal)) name = name.Substring(8);
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name) + " / v" + key.Substring(suffix + 2);
        }

        private void RebuildResourceChoices()
        {
            _resourceChoices.Clear();
            foreach (var group in _entries.Keys.GroupBy(EconomyResources.ValueType))
            {
                string[] keys = group.OrderBy(ResourceTitle, StringComparer.Ordinal).ToArray();
                _resourceChoices.Add(group.Key, new ReferenceChoices(keys, keys.Select(key => new GUIContent(ResourceTitle(key), key)).ToArray()));
            }
        }

        internal ReferenceChoices ResourcesOf(Type type) => _resourceChoices.TryGetValue(type, out var choices)
            ? choices : new ReferenceChoices(Array.Empty<string>(), Array.Empty<GUIContent>());
        internal ReferenceChoices Items => _itemChoices;
        internal ReferenceChoices GrantTargets => _grantChoices;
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
            if (_draft.Value is CatalogDefinition selected) Include(selected, _selected);
            if (_entries != null && _entries.TryGetValue(SaveKeys.ConfigVersion(_version), out var manifestEntry))
            {
                var manifest = _draft.Value is EconomyManifest draftManifest ? draftManifest : (EconomyManifest)EconomyResources.ReadValue(manifestEntry);
                foreach (string key in manifest.Catalogs ?? Array.Empty<string>())
                    if (key != null && key != _selected && _entries.TryGetValue(key, out var entry))
                        Include((CatalogDefinition)EconomyResources.ReadValue(entry), key);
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

            void Include(CatalogDefinition catalog, string source)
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
    }
}
