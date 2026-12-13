using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.UI;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace Golfie.Editor.Economy
{
    public static partial class EconomyResources
    {
        internal static Dictionary<string, Item> NativeItems()
        {
            var items = new Dictionary<string, Item>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:Item"))
            {
                var item = AssetDatabase.LoadAssetAtPath<Item>(AssetDatabase.GUIDToAssetPath(guid));
                if (!item || string.IsNullOrWhiteSpace(item.USku)) continue;
                if (!items.TryAdd(item.USku, item))
                    throw new InvalidOperationException("More than one native item uses uSKU " + item.USku + ".");
            }
            return items;
        }

        internal static string ContentIssue(Item item, AddressableAssetSettings settings)
        {
            if (!item) return "No native item asset";
            if (!settings) return "Addressables settings are missing";
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(item));
            var entry = settings.FindAssetEntry(guid, true);
            if (entry == null || entry.address != item.USku) return "The native item needs an Addressables address matching its uSKU";
            if (item is not Skin skin) return null;
            if (skin.Visual == null || string.IsNullOrEmpty(skin.Visual.AssetGUID) || !skin.Visual.editorAsset) return "The skin has no visual prefab";
            if (settings.FindAssetEntry(skin.Visual.AssetGUID, true) == null) return "The skin's visual prefab is not Addressable";
            return null;
        }

        internal static Dictionary<string, AddressableAssetEntry> AddressableKeys(AddressableAssetSettings settings)
        {
            var keys = new Dictionary<string, AddressableAssetEntry>(StringComparer.Ordinal);
            if (!settings) return keys;
            var entries = new List<AddressableAssetEntry>();
            settings.GetAllAssets(entries, false, group => group.IncludeInBuild);
            foreach (var entry in entries)
            {
                var schema = entry.parentGroup.GetSchema<BundledAssetGroupSchema>();
                string folderKey = entry.GetCatalogFolderKey(schema?.IncludeFolderKeysInCatalog ?? true,
                    schema?.IncludeAddressesForFolderChildren ?? true, out bool includeAddress);
                if (includeAddress && (schema == null || schema.IncludeAddressInCatalog)) Add(entry.address, entry);
                if (schema == null || schema.IncludeGUIDInCatalog) Add(entry.guid, entry);
                if (schema == null || schema.IncludeLabelsInCatalog)
                    foreach (string label in entry.labels) Add(label, entry);
                Add(folderKey, entry);
            }
            return keys;

            void Add(string key, AddressableAssetEntry entry)
            {
                if (string.IsNullOrEmpty(key)) return;
                if (!keys.TryGetValue(key, out var previous)) keys.Add(key, entry);
                else if (previous != null && previous.guid != entry.guid) keys[key] = null;
            }
        }

        internal static string CourseMapIssue(string address, int courseCount,
            IReadOnlyDictionary<string, AddressableAssetEntry> entries)
        {
            if (string.IsNullOrEmpty(address)) return "Choose an Addressable map prefab";
            if (!entries.TryGetValue(address, out var entry)) return "The map address is missing from Addressables";
            if (entry == null || entry.address != address) return "The map address must identify one unambiguous Addressables entry";
            var schema = entry.parentGroup.GetSchema<BundledAssetGroupSchema>();
            if (!entry.parentGroup.IncludeInBuild || schema != null && !schema.IncludeAddressInCatalog)
                return "The map group must include its assets and addresses in the build";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.AssetPath);
            if (!prefab || !PrefabUtility.IsPartOfPrefabAsset(prefab) || !prefab.TryGetComponent<CourseMap>(out var map))
                return "The map address must point to a prefab with CourseMap on its root";
            try { map.ValidateLayout(); }
            catch (InvalidOperationException error) { return error.Message; }
            return map.Count < courseCount ? $"The map has {map.Count} course slots but the catalog needs {courseCount}" : null;
        }

        // Scope asset discovery to one review. Variants can reference the same map or item.
        private sealed class PublicationContent
        {
            private readonly AddressableAssetSettings _settings = AddressableAssetSettingsDefaultObject.Settings;
            private readonly Dictionary<string, Item> _native = NativeItems();
            private readonly Dictionary<string, AddressableAssetEntry> _addresses;
            private readonly HashSet<string> _checkedSkus = new(StringComparer.Ordinal);
            private readonly HashSet<(string Address, int Count)> _checkedMaps = new();

            internal PublicationContent() => _addresses = AddressableKeys(_settings);

            internal void Validate(EconomyDefinition definition, IReadOnlyDictionary<string, string> inventory)
            {
                var failures = new List<string>();
                foreach (var (offer, _) in definition.Offers.Values)
                {
                    Check(offer.USku);
                    foreach (var grant in definition.Items[offer.USku].Grants)
                        if (inventory.TryGetValue(grant.Key, out string sku)) Check(sku);
                }
                foreach (var catalog in definition.CourseCatalogs)
                {
                    if (!_checkedMaps.Add((catalog.MapPrefabAddress, catalog.Courses.Length))) continue;
                    string issue = CourseMapIssue(catalog.MapPrefabAddress, catalog.Courses.Length, _addresses);
                    if (issue != null) failures.Add(catalog.Id + ": " + issue + ".");
                }
                if (failures.Count > 0)
                    throw new InvalidOperationException("Publication requires usable content for every course area, offer and inventory grant:\n" + string.Join("\n", failures));

                void Check(string sku)
                {
                    if (!_checkedSkus.Add(sku)) return;
                    _native.TryGetValue(sku, out var asset);
                    string issue = ContentIssue(asset, _settings);
                    if (issue != null) failures.Add(sku + ": " + issue + ".");
                }
            }
        }
    }
}
