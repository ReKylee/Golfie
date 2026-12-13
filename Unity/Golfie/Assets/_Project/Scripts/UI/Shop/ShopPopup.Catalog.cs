using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Economy;
using UnityEngine;

namespace Golfie.UI
{
	public sealed partial class ShopPopup
	{
		private async void LoadCatalogs(EconomyDefinition definition)
		{
			int generation = ++_loadGeneration;
			_loadingItems = true;
			_loadingPrices = false;
			LoadPrices();
			try
			{
				var items = await _content.LoadShopAsync(definition);
				if (!this || generation != _loadGeneration) return;
				RetireChangedOffers(definition);
				_catalogs = definition.ShopCatalogs;
				_presentations = items;
			}
			catch (Exception error)
			{
				if (!this || generation != _loadGeneration) return;
				Debug.LogWarning($"Shop content unavailable: {error.Message}", this);
				gameObject.SetActive(false);
				return;
			}
			_loadingItems = false;
			RefreshOffers(checkPrices: true);
		}

		private void RetireChangedOffers(EconomyDefinition next)
		{
			if (_catalogs == null) return;
			contentsPopup.Close();
			var active = new HashSet<string>(StringComparer.Ordinal);
			foreach (var catalog in next.ShopCatalogs) active.Add(catalog.Id);
			foreach (var previous in _catalogs)
			{
				if (!active.Contains(previous.Id) && _sections.Remove(previous.Id, out var section))
				{
					section.gameObject.SetActive(false);
					Destroy(section.gameObject);
				}
				foreach (var offer in previous.Offers)
				{
					if (!_rows.TryGetValue(offer.CatalogListingId, out var row)) continue;
					if (next.Offers.TryGetValue(offer.CatalogListingId, out var current) &&
						ReferenceEquals(current.Offer, offer) && row.Item == next.Items[offer.USku]) continue;
					Retire(row);
				}
			}
		}

		private void ClearRows()
		{
			_catalogs = null;
			_rows.Clear();
			foreach (var section in _sections.Values)
			{
				section.gameObject.SetActive(false);
				Destroy(section.gameObject);
			}
			_sections.Clear();
		}

		private void Retire(ShopOfferRow row)
		{
			// A price change between pointer down and up must retire the old button.
			_rows.Remove(row.Offer.CatalogListingId);
			row.gameObject.SetActive(false);
			Destroy(row.gameObject);
		}

		private ShopOfferRow CreateRow(ShopCatalogSection section, Item item, OfferDefinition offer, string quote)
		{
			var row = Instantiate(template, section.transform);
			row.Bind(item, _economy.Definition.Items[offer.USku], offer, quote, _presentations, contentsPopup, () =>
			{
				if (row && row.isActiveAndEnabled) Buy(offer, quote);
			});
			_rows.Add(offer.CatalogListingId, row);
			return row;
		}

		private void RefreshOffers(bool checkPrices = false, bool loadPrices = false)
		{
			CancelRefresh();
			if (!isActiveAndEnabled || _loadingItems) return;
			var definition = _economy.Definition;
			if (!ReferenceEquals(_catalogs, definition.ShopCatalogs))
			{
				LoadCatalogs(definition);
				return;
			}
			if (loadPrices)
			{
				LoadPrices();
				CancelRefresh();
			}
			checkPrices |= _refreshPricesRequested;
			_refreshPricesRequested = false;
			var shop = _economy.Shop;
			bool online = _save.IsOnline;
			_shownBlockReason = PurchaseBlockReason(online);
			string unquotedPrice = online && _loadingPrices ? "Checking price" : "Price unavailable";
			int sectionPosition = 0;
			foreach (var catalog in _catalogs)
			{
				_sections.TryGetValue(catalog.Id, out var section);
				int position = 0;
				foreach (var offer in catalog.Offers)
				{
					_rows.TryGetValue(offer.CatalogListingId, out var row);
					var item = _presentations[offer.USku];
					if (!InCategory(item is Skin))
					{
						if (row && row.gameObject.activeSelf) row.gameObject.SetActive(false);
						continue;
					}
					var state = shop.Availability(offer);
					if (state == OfferAvailability.Closed)
					{
						if (row) Retire(row);
						continue;
					}
					string quote = row ? row.QuotedPrice : null;
					if (offer.Kind == PurchaseKind.Iap && !_loadingPrices && online &&
						(checkPrices || !row || !row.gameObject.activeSelf))
						quote = _iap.LocalizedPrice(offer);
					if (row && row.QuotedPrice != quote)
					{
						Retire(row);
						row = null;
					}
					if (!section)
					{
						section = Instantiate(sectionTemplate, offers.content);
						section.Bind(catalog.Id);
						_sections.Add(catalog.Id, section);
					}
					if (!row)
					{
						if (offer.Kind == PurchaseKind.Wallet) quote = WalletPrice(offer);
						row = CreateRow(section, item, offer, quote);
					}
					string reason = _shownBlockReason ?? UnavailableReason(row, state, shop);
					row.ShowEligibility(reason == null && state == OfferAvailability.Purchasable, reason, unquotedPrice);
					section.Place(row, position++);
				}
				if (!section) continue;
				section.ShowCount(position);
				if (position == 0) continue;
				if (section.transform.GetSiblingIndex() != sectionPosition) section.transform.SetSiblingIndex(sectionPosition);
				sectionPosition++;
			}
			RefreshDiamondAd();
			RefreshEmptyState(sectionPosition == 0);
			RefreshStatus(online);
			if (!_openWhenReady) return;
			_openWhenReady = false;
			if (_save.ActiveAttempt != null) gameObject.SetActive(false);
			else ShowCatalog();
		}
	}
}
