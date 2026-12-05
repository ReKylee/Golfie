using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace Golfie.Economy.Editor
{
	internal static class NativeListings
	{
		internal static ILookup<string, string> PathsById() =>
			AssetDatabase.FindAssets("t:CatalogItemAsset").Select(AssetDatabase.GUIDToAssetPath)
				.Where(path => path.EndsWith(".ucat", StringComparison.OrdinalIgnoreCase))
				.ToLookup(path => Path.GetFileNameWithoutExtension(path), StringComparer.Ordinal);

		// Offline authoring checks for build and export. Only Remote Catalog can enable live checkout.
		internal static string ValidationError(Shop shop)
		{
			var listings = PathsById();
			foreach (var offer in shop.Offers)
			{
				var paths = listings[offer.CatalogListingId];
				if (offer is not IapOffer)
				{
					if (paths.Any()) return $"Wallet listing '{offer.CatalogListingId}' collides with a native listing.";
					continue;
				}
				if (paths.Count() != 1)
					return $"Expected one native listing '{offer.CatalogListingId}.ucat' for '{offer.USku}'.";
				if (ReadSku(paths.Single()) != offer.USku)
					return $"Check the reward on '{offer.CatalogListingId}', then select Sync uSKU.";
			}
			return null;
		}

		internal static string ReadSku(string path)
		{
			if (!File.Exists(path) || !path.EndsWith(".ucat", StringComparison.OrdinalIgnoreCase)) return string.Empty;
			try
			{
				// Golfie requires an explicit uSKU independent of the listing filename.
				var sku = ReadListing(path)["uSKU"];
				return sku?.Type == JTokenType.String ? (string)sku : string.Empty;
			}
			catch (JsonException)
			{
				// Keep the item invalid. Unity IAP reports file errors in its Inspector.
				return string.Empty;
			}
		}

		internal static bool WriteSku(string path, string sku)
		{
			if (!Item.IsUSku(sku)) throw new ArgumentException("Set a valid uSKU on the reward first.", nameof(sku));
			if (!string.Equals(Path.GetExtension(path), ".ucat", StringComparison.OrdinalIgnoreCase))
				throw new ArgumentException("Select a Unity IAP listing.", nameof(path));

			var data = ReadListing(path);
			if (data["uSKU"]?.Type == JTokenType.String && (string)data["uSKU"] == sku) return false;
			data["uSKU"] = sku;
			File.WriteAllText(path, data.ToString(Formatting.Indented) + Environment.NewLine);
			return true;
		}

		// Preserve native price precision and date strings when editing a listing.
		private static JObject ReadListing(string path)
		{
			using var file = File.OpenText(path);
			using var reader = new JsonTextReader(file) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal };
			var data = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
			if (reader.Read()) throw new JsonReaderException("Unexpected content after listing.");
			return data;
		}
	}
}
