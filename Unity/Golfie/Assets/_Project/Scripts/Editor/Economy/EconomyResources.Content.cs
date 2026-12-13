using System;
using System.Collections.Generic;
using System.IO;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.UI;
using Unity.Services.DeploymentApi.Editor;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Purchasing.Editor.Authoring.Core;
using UnityEditor.Purchasing.Editor.Authoring.Core.Model;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ResourceManagement.Util;

namespace Golfie.Editor.Economy
{
    public static partial class EconomyResources
    {
        // Only imported assets supply paths. Designer-entered IDs are exact lookup keys.
        internal static Dictionary<string, string> ListingPaths()
        {
            var paths = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:Object", new[] { ListingFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".ucat", StringComparison.OrdinalIgnoreCase)) continue;
                string id = Path.GetFileNameWithoutExtension(path);
                if (!paths.TryAdd(id, path))
                    throw new InvalidOperationException($"Duplicate Unity IAP listing {id} in {paths[id]} and {path}.");
            }
            return paths;
        }

        internal static string ListingPath(string id, IReadOnlyDictionary<string, string> paths = null) =>
            !string.IsNullOrEmpty(id) && (paths ?? ListingPaths()).TryGetValue(id, out string path) ? path :
                throw new InvalidOperationException($"No Unity IAP listing for '{id}' in {ListingFolder}.");

        internal static Dictionary<string, Item> NativeItems()
        {
            var items = new Dictionary<string, Item>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:Item", new[] { ItemFolder }))
            {
                var item = AssetDatabase.LoadAssetAtPath<Item>(AssetDatabase.GUIDToAssetPath(guid));
                if (!item || string.IsNullOrWhiteSpace(item.USku)) continue;
                if (!items.TryAdd(item.USku, item))
                    throw new InvalidOperationException("More than one native item uses uSKU " + item.USku + ".");
            }
            return items;
        }

        internal static string ContentIssue(Item item, IReadOnlyDictionary<string, AddressableAssetEntry> entries)
        {
            if (!item) return "No native item asset";
            // Runtime resolves the item by uSKU and the skin's AssetReference by GUID. An
            // entry can exist in Editor settings while either key is absent from the build.
            if (!entries.TryGetValue(item.USku, out var entry) || entry == null ||
                entry.address != item.USku || entry.AssetPath != AssetDatabase.GetAssetPath(item))
                return "The build needs a unique item address matching the uSKU";
            if (item is not Skin skin) return null;
            if (skin.Visual == null || string.IsNullOrEmpty(skin.Visual.AssetGUID) || !skin.Visual.editorAsset) return "The skin has no visual prefab";
            string guid = skin.Visual.AssetGUID;
            if (!entries.TryGetValue(guid, out var visual) || visual == null || visual.guid != guid)
                return "The build must include the skin visual and its Addressables GUID";
            return null;
        }

        // Only the map already in Game can have an authoring address without a second copy in a bundle.
        private static AddressableAssetEntry EmbeddedMap(AddressableAssetSettings settings)
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Game.unity");
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (!root.TryGetComponent(out MapViewport viewport)) continue;
                    using var serialized = new SerializedObject(viewport);
                    var map = serialized.FindProperty("defaultMap").objectReferenceValue;
                    if (!map) break;
                    string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(map);
                    return settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
                }
                return null;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        internal static Dictionary<string, AddressableAssetEntry> AddressableKeys(AddressableAssetSettings settings,
            out string embeddedAddress, bool localOnly = false)
        {
            var keys = new Dictionary<string, AddressableAssetEntry>(StringComparer.Ordinal);
            embeddedAddress = null;
            if (!settings) return keys;
            var embedded = EmbeddedMap(settings);
            if (embedded != null)
            {
                embeddedAddress = embedded.address;
                if (!embedded.parentGroup.IncludeInBuild) Add(embedded.address, embedded);
            }
            var entries = new List<AddressableAssetEntry>();
            settings.GetAllAssets(entries, false, Available);
            foreach (var entry in entries)
            {
                var schema = entry.parentGroup.GetSchema<BundledAssetGroupSchema>();
                if (schema != null && !schema.IsEnabled) schema = null;
                var directory = schema == null ? entry.parentGroup.GetSchema<ContentDirectoryGroupSchema>() : null;
                bool labels = schema?.IncludeLabelsInCatalog ?? directory.IncludeLabelsInCatalog;
                bool includeAddress = true;
                string folderKey = schema == null && !labels ? null : entry.GetCatalogFolderKey(
                    schema?.IncludeFolderKeysInCatalog ?? directory.IncludeFolderKeysInCatalog,
                    schema?.IncludeAddressesForFolderChildren ?? directory.IncludeAddressesForFolderChildren, out includeAddress);
                if (includeAddress && (schema == null || schema.IncludeAddressInCatalog)) Add(entry.address, entry);
                if (schema == null || schema.IncludeGUIDInCatalog) Add(entry.guid, entry);
                if (labels)
                    foreach (string label in entry.labels) Add(label, entry);
                Add(folderKey, entry);
            }
            return keys;

            bool Available(AddressableAssetGroup group)
            {
                if (!group.IncludeInBuild) return false;
                if (group.GetSchema<BundledAssetGroupSchema>() is { IsEnabled: true } bundle)
                    return !localOnly || !ResourceManagerConfig.IsPathRemote(bundle.LoadPath.GetValue(settings));
                // Addressables 5 supports local Content Directories. Remote assets use bundles.
                return group.GetSchema<ContentDirectoryGroupSchema>() is { IsEnabled: true } directory &&
                    !ResourceManagerConfig.IsPathRemote(directory.LoadPath.GetValue(settings));
            }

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
            if (entry.parentGroup.IncludeInBuild && schema is { IsEnabled: true, IncludeAddressInCatalog: false })
                return "The map group must include its addresses in the build";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.AssetPath);
            if (!prefab || !PrefabUtility.IsPartOfPrefabAsset(prefab)) return "The map address must point to a prefab";
            try { CourseMap.ValidatePrefab(prefab, courseCount); }
            catch (InvalidOperationException error) { return error.Message; }
            return null;
        }

        // Scope asset discovery to one review. Variants can reference the same map or item.
        private sealed class PublicationContent
        {
            private Dictionary<string, string> _listingPaths;
            private readonly Dictionary<string, CatalogItem> _listings = new(StringComparer.Ordinal);
            private readonly HashSet<string> _googleProducts = new(StringComparer.Ordinal);
            private readonly Dictionary<string, Item> _native = NativeItems();
            private readonly Dictionary<string, AddressableAssetEntry> _addresses;
            private readonly HashSet<string> _checkedSkus = new(StringComparer.Ordinal);
            private readonly HashSet<(string Address, int Count)> _checkedMaps = new();

            internal readonly string EmbeddedAddress;
            internal IReadOnlyDictionary<string, CatalogItem> ValidatedListings => _listings;

            internal void ValidateListing(string id, ItemDefinition item)
            {
                string path = ListingPath(id, _listingPaths ??= ListingPaths());
                if (!_listings.TryGetValue(path, out var listing))
                {
                    listing = ReadListing(path);
                    foreach (var issue in listing.Validate())
                        if (issue.Level == SeverityLevel.Error)
                            throw new InvalidOperationException($"{path}: {issue.Detail}");
                    string googleId = listing.GetStoreIdOverride(StoreId.Google) ?? listing.uSku;
                    if (googleId != listing.uSku || !_googleProducts.Add(googleId))
                        throw new InvalidOperationException($"{path} needs a unique Google Play product ID matching its uSKU.");
                    _listings.Add(path, listing);
                }

                // Overrides can change the item or its grants while retaining the same listing ID.
                if (listing.uSku != item.USku)
                    throw new InvalidOperationException($"{path} sells {listing.uSku}, but this offer references {item.USku}.");
                var type = Array.Exists(item.Grants, grant => grant.Limit == 1)
                    ? ProductType.NonConsumable : ProductType.Consumable;
                if (listing.ProductType != type)
                    throw new InvalidOperationException($"{path} must be {type} for the grants on {item.USku}.");
            }

            internal PublicationContent(bool localOnly = false) =>
                _addresses = AddressableKeys(AddressableAssetSettingsDefaultObject.Settings, out EmbeddedAddress, localOnly);

            internal void Validate(EconomyDefinition definition)
            {
                var failures = new List<string>();
                foreach (string sku in definition.ShopContent) Check(sku);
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
                    string issue = ContentIssue(asset, _addresses);
                    if (issue != null) failures.Add(sku + ": " + issue + ".");
                }
            }
        }
    }
}
