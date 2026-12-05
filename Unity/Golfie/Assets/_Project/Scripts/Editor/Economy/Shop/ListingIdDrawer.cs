using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace Golfie.Economy.Editor
{
	internal static class ListingIdDrawer
	{
		private static Dictionary<string, string> _skus;
		private static uint _version;

		private static Dictionary<string, string> Listings()
		{
			uint version = AssetDatabase.GlobalArtifactDependencyVersion;
			if (_skus == null || _version != version)
			{
				_skus = NativeListings.PathsById().Where(g => Shop.IsListingId(g.Key) && g.Count() == 1)
					.ToDictionary(g => g.Key, g => DisplaySku(g.Single()), StringComparer.Ordinal);
				_version = version;
			}
			return _skus;

			static string DisplaySku(string path)
			{
				try { return NativeListings.ReadSku(path); }
				catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
			}
		}

		internal static string Pick(Rect rect, string id)
		{
			var selected = OdinSelector<string>.DrawSelectorDropdown(rect,
				string.IsNullOrEmpty(id) ? "Choose listing..." : id, button => OpenSelector(button, id), EditorStyles.popup);
			return selected?.SingleOrDefault() ?? id;
		}

		internal static string MatchingId(ShopItem item)
		{
			if (!Item.IsUSku(item.USku)) return "";
			var matches = Listings().Where(pair => pair.Value == item.USku).Take(2).ToArray();
			return matches.Length == 1 ? matches[0].Key : "";
		}

		internal static ShopItem MatchingItem(string id)
		{
			if (string.IsNullOrEmpty(id) || !Listings().TryGetValue(id, out string sku) || !Item.IsUSku(sku))
				return null;

			ShopItem match = null;
			foreach (string guid in AssetDatabase.FindAssets("t:ShopItem"))
			{
				var item = AssetDatabase.LoadAssetAtPath<ShopItem>(AssetDatabase.GUIDToAssetPath(guid));
				if (!item || item.USku != sku) continue;
				if (match) return null;
				match = item;
			}
			return match;
		}

		internal static void DrawLink(Rect rect, IapOffer offer)
		{
			string id = offer.CatalogListingId;
			if (string.IsNullOrEmpty(id))
				Status("Pick listing", "Choose a native IAP listing.");
			else if (!Listings().TryGetValue(id, out string sku))
				Status("Check listing", $"Expected one {id}.ucat. Choose the current listing ID.");
			else if (!offer.Item)
				Status("Pick reward", $"Assign a reward for {id}.ucat.");
			else if (!Item.IsUSku(offer.USku))
				Status("Invalid uSKU", "Set a valid uSKU on the reward asset.");
			else if (sku == offer.USku)
				Status("IAP linked", $"{id}.ucat and the reward share {sku}.");
			else if (sku == null)
			{
				if (GUI.Button(rect, new GUIContent("Retry", $"Could not read {id}.ucat."), EditorStyles.miniButton))
					_skus = null;
			}
			else if (GUI.Button(rect, new GUIContent("Sync uSKU", $"Write {offer.USku} to {id}.ucat."), EditorStyles.miniButton))
				Sync(offer);

			void Status(string text, string hint) => GUI.Label(rect, new GUIContent(text, hint), EditorStyles.centeredGreyMiniLabel);
		}

		private static void Sync(IapOffer offer)
		{
			// Recheck the local file before replacing a value cached for display.
			_skus = null;
			string id = offer.CatalogListingId;
			var paths = NativeListings.PathsById()[id];
			if (paths.Count() != 1)
			{
				EditorUtility.DisplayDialog("Check listing ID", $"Expected exactly one {id}.ucat. Select its current name.", "OK");
				return;
			}
			string path = paths.Single();
			try
			{
				string previous = NativeListings.ReadSku(path);
				if (previous == offer.USku) return;
				if (!string.IsNullOrEmpty(previous) && !EditorUtility.DisplayDialog("Change listing uSKU?",
					$"Replace {previous} with {offer.USku} in {path}? This edits the local file.", "Replace", "Cancel"))
					return;
				if (NativeListings.WriteSku(path, offer.USku))
					AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
			}
			catch (Exception error) when (error is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
			{
				EditorUtility.DisplayDialog("Could not update listing", $"{path}\n{error.Message}", "OK");
			}
		}

		private static OdinSelector<string> OpenSelector(Rect rect, string current)
		{
			var ids = Listings().Keys.OrderBy(id => id, StringComparer.Ordinal);
			var picker = new GenericSelector<string>("Unique Unity IAP listings", false, id => id, ids);
			picker.EnableSingleClickToSelect();
			if (!string.IsNullOrEmpty(current)) picker.SetSelection(current);
			picker.ShowInPopup(rect);
			return picker;
		}
	}
}
