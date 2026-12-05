using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using Golfie.Save;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable, DataContract]
	public sealed partial class Shop
	{
#if UNITY_EDITOR
		[AssetsOnly, ListDrawerSettings(DefaultExpandedState = true), InlineEditor(Expanded = true)]
#endif
		[DataMember(IsRequired = true)]
		[SerializeField, Tooltip("Catalogs included in this rules release. Listing IDs must be unique across catalogs.")]
		private ShopCatalog[] catalogs = Array.Empty<ShopCatalog>();

		public IReadOnlyList<ShopCatalog> Catalogs => catalogs;
		public IEnumerable<ShopOffer> Offers => catalogs.Where(c => c != null).SelectMany(c => c.Offers);

#if UNITY_EDITOR || GOLFIE_CLOUD
#if UNITY_EDITOR
		[Newtonsoft.Json.JsonProperty("items")]
#endif
		internal IEnumerable<ShopItem> Items
		{
			get
			{
				var seen = new HashSet<ShopItem>();
				foreach (var offer in Offers)
				{
					if (!seen.Add(offer.Item)) continue;
					yield return offer.Item;
					if (offer.Item is Bundle bundle)
						for (int i = 0; i < bundle.Skins.Length; i++)
							if (seen.Add(bundle.Skins[i]))
								yield return bundle.Skins[i];
				}
			}
		}
#endif

		public IEnumerable<ShopOffer> AvailableOffers(ISaveReader player, DateTimeOffset now)
		{
			foreach (var catalog in catalogs)
			{
				if (catalog == null || !catalog.Window.IsOpen(player, now))
					continue;
				foreach (var offer in catalog.Offers)
					if (offer != null && offer.Window.IsOpen(player, now) &&
						TryFind<ShopOffer>(offer.CatalogListingId, offer.USku, out _, out var current) && current == offer)
						yield return offer;
			}
		}

		/// <summary>
		/// Checks the catalog, listing, balances and ownership before starting a purchase.
		/// </summary>
		public bool CanPurchase<T>(string catalogListingId, string uSku, ISaveReader player, DateTimeOffset now) where T : ShopOffer =>
			TryGetAvailableOffer<T>(catalogListingId, uSku, player, now, out var offer) && CanReceive(offer, player);

		public bool CanPurchase(ShopOffer selected, ISaveReader player, DateTimeOffset now) =>
			selected != null && TryGetAvailableOffer<ShopOffer>(selected.CatalogListingId, selected.USku, player, now, out var current) &&
			current == selected && CanReceive(current, player);

		private static bool CanReceive(ShopOffer offer, ISaveReader player) =>
			player.Load(SaveKeys.LastReceipt).Attempt.Id == Guid.Empty &&
			(offer is not WalletOffer wallet || wallet.Prices.All(cost => player.LoadBalance(cost.Type) >= cost)) && offer.Item.CanReceive(player);

		internal bool TryGetAvailableOffer<T>(string catalogListingId, string uSku, ISaveReader player, DateTimeOffset now,
			out T offer) where T : ShopOffer
		{
			if (TryFind<T>(catalogListingId, uSku, out var catalog, out offer) &&
				catalog.Window.IsOpen(player, now) && offer.Window.IsOpen(player, now))
				return true;
			offer = null;
			return false;
		}

		// Reads for a transaction must be prepared before evaluating the player's sale windows.
		internal bool TryFind<T>(string catalogListingId, string uSku, out ShopCatalog catalog, out T offer) where T : ShopOffer
		{
			catalog = null;
			offer = null;
			if (string.IsNullOrEmpty(catalogListingId) || string.IsNullOrEmpty(uSku))
				return false;

			ShopCatalog owner = null;
			T match = null;
			foreach (var source in catalogs)
			{
				if (source == null || !source.TryGetRow(catalogListingId, out int row)) continue;
				// Even a closed catalog reserves its listing IDs.
				if (owner != null || row < 0 || source.Offers[row] is not T entry ||
					entry.CatalogListingId != catalogListingId || entry.USku != uSku || OfferError(entry) != null)
					return false;
				owner = source;
				match = entry;
			}
			catalog = owner;
			offer = match;
			return match != null;
		}

		internal IEnumerable<int> TriggerCourses()
		{
			foreach (var catalog in catalogs)
			{
				if (catalog.Window.FirstWinCourseId > 0)
					yield return catalog.Window.FirstWinCourseId;
				foreach (var offer in catalog.Offers)
					if (offer.Window.FirstWinCourseId > 0)
						yield return offer.Window.FirstWinCourseId;
			}
		}
	}
}
