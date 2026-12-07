using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Save;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;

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

        internal static void ValidateContent(EconomyDefinition definition)
        {
            var index = new EconomyIndex(definition);
            var native = NativeItems();
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            var grantedItems = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string sku in index.Items.Keys) grantedItems.Add(SaveKeys.ItemCount(sku).Name, sku);
            var checkedSkus = new HashSet<string>(StringComparer.Ordinal);
            var failures = new List<string>();
            foreach (var offer in index.Offers.Values)
            {
                Check(offer.USku);
                foreach (var grant in index.Items[offer.USku].Grants)
                {
                    if (grantedItems.TryGetValue(grant.Key, out string sku)) Check(sku);
                    else if (grant.Key.StartsWith("item_", StringComparison.Ordinal))
                        failures.Add(offer.USku + ": inventory grant " + grant.Key + " has no catalog item definition.");
                }
            }
            if (failures.Count > 0)
                throw new InvalidOperationException("Publication requires usable content for every offered item and inventory grant:\n" + string.Join("\n", failures));

            void Check(string sku)
            {
                if (!checkedSkus.Add(sku)) return;
                native.TryGetValue(sku, out var asset);
                string issue = ContentIssue(asset, settings);
                if (issue != null) failures.Add(sku + ": " + issue + ".");
            }
        }
    }
}
