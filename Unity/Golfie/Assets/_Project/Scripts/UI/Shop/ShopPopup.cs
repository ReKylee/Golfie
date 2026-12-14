using System;
using System.Collections.Generic;
using Golfie.Advertisements;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Purchasing;
using Golfie.Save;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
	public enum ShopCategory { All, Skins, Packs }

	public sealed class ShopPopup : MonoBehaviour
	{
		[SerializeField, Required] private Popup popup;
		[SerializeField, Required] private ShopCatalogSection sectionTemplate;
		[SerializeField, Required] private ShopContentsPopup contentsPopup;
		[SerializeField, Required] private ScrollRect offers;
		[SerializeField, Required] private TMP_Text status;
		[SerializeField, Required] private TMP_Text empty;
		[SerializeField, RequiredListLength(3, 3)] private GameObject[] categoryMarkers;
		[SerializeField, Required] private ParentalGate parentalGate;
		[SerializeField, Required] private RewardedAdButton diamondOffer;
		[SerializeField, Required] private TMP_Text diamondReward;

		private Dictionary<ShopCatalogDefinition, ShopCatalogSection> _sections = new();
		private ShopCatalogDefinition[] _catalogs;
		private IShopContent _content;
		private IAdBanners _banners;
		private IAnalyticsService _analytics;
		private ISaveService _save;
		private IShopEconomy _economy;
		private IIapService _iap;
		private ShopCheckout _checkout;
		private ShopCategory _category;
		private int _reward, _loadGeneration;
		private bool _wasOnline, _refreshRequested, _refreshPricesRequested;
		private bool _loadingItems, _openWhenReady;
		private string _shownBlockReason;

		public void Open()
		{
			if (isActiveAndEnabled || ServiceProvider.Save.ActiveAttempt != null) return;
			// OnEnable starts item and price requests together. Only the items delay the opening animation.
			gameObject.SetActive(true);
			if (!isActiveAndEnabled) return;
			if (_loadingItems)
			{
				_openWhenReady = true;
				var group = popup.GetComponent<CanvasGroup>();
				group.alpha = 0f;
				group.interactable = group.blocksRaycasts = false;
				return;
			}
			ShowCatalog();
		}

		private void ShowCatalog()
		{
			popup.Open();
			_analytics?.RecordShopOpened();
			_banners?.SetBanner(AdPlacement.ShopBanner, true);
			offers.verticalNormalizedPosition = 1;
		}

		private void OnEnable()
		{
			var save = ServiceProvider.Save;
			var iap = ServiceProvider.Iap;
			if (!ReferenceEquals(_save, save) || !ReferenceEquals(_iap, iap)) ClearSections();
			_content = ServiceProvider.Content;
			_analytics = ServiceProvider.Analytics;
			_banners = ServiceProvider.Ads;
			_save = save;
			_economy = ServiceProvider.Economy;
			_iap = iap;
			_checkout = new ShopCheckout(save, _economy, iap, ServiceProvider.Account?.LocalOnly == true);
			_wasOnline = _save.IsOnline;
			_save.ProgressChanged += RequestRefresh;
			_save.SessionChanged += RequestRefresh;
			_economy.SaleWindowChanged += RequestRefresh;
			_save.StatusChanged += SaveStatusChanged;
			_iap.StatusChanged += StoreStatusChanged;

			RefreshOffers(loadPrices: true);
		}

		private void OnDisable()
		{
			_banners?.SetBanner(AdPlacement.ShopBanner, false);
			_save.ProgressChanged -= RequestRefresh;
			_save.SessionChanged -= RequestRefresh;
			_economy.SaleWindowChanged -= RequestRefresh;
			_save.StatusChanged -= SaveStatusChanged;
			_iap.StatusChanged -= StoreStatusChanged;
			_checkout.Invalidate();
			if (contentsPopup) contentsPopup.Close();
			CancelRefresh();
			_openWhenReady = _loadingItems = _refreshPricesRequested = false;
			++_loadGeneration;
		}

		private void OnApplicationPause(bool paused)
		{
			if (!paused && isActiveAndEnabled) RefreshOffers(loadPrices: true);
		}

		// Unity's persistent button events serialize an integer argument.
		public void SelectCategory(int category) => SelectCategory((ShopCategory)category);

		public void SelectCategory(ShopCategory category)
		{
			if ((uint)category > (uint)ShopCategory.Packs) return;
			_category = category;
			for (int i = 0; i < categoryMarkers.Length; i++) categoryMarkers[i].SetActive(i == (int)category);
			RefreshOffers();
			offers.verticalNormalizedPosition = 1;
		}

		public void ReportAd(bool displayed)
		{
			_checkout.ReportAd(displayed);
			RefreshStatus();
		}

		// Coalesce store and save notifications from a transaction before layout.
		private void RequestRefresh()
		{
			if (_refreshRequested || !isActiveAndEnabled) return;
			_refreshRequested = true;
			Canvas.preWillRenderCanvases += RenderChanges;
		}

		private void CancelRefresh()
		{
			if (!_refreshRequested) return;
			_refreshRequested = false;
			Canvas.preWillRenderCanvases -= RenderChanges;
		}

		private void RenderChanges() => RefreshOffers();

		private void SaveStatusChanged()
		{
			bool online = _save.IsOnline;
			if (online != _wasOnline)
			{
				_wasOnline = online;
				_checkout.Invalidate();
				RefreshOffers(loadPrices: online);
			}
			else if (!_refreshRequested && !_loadingItems)
			{
				if (_shownBlockReason != _checkout.BlockReason) RequestRefresh();
				else RefreshStatus();
			}
		}

		private void StoreStatusChanged()
		{
			// A native price lookup can report a store change during RefreshOffers.
			_checkout.StoreStatusChanged();
			_refreshPricesRequested = true;
			RequestRefresh();
		}

		private async void LoadPrices()
		{
			if (!await _checkout.LoadPricesAsync()) return;
			_refreshPricesRequested = true;
			RequestRefresh();
		}

		private async void LoadCatalogs(EconomyDefinition definition)
		{
			int generation = ++_loadGeneration;
			_loadingItems = true;
			_checkout.Invalidate();
			LoadPrices();
			try
			{
				var items = await _content.LoadShopAsync(definition);
				if (!this || generation != _loadGeneration) return;
				if (_catalogs != null) contentsPopup.Close();
				var sections = new Dictionary<ShopCatalogDefinition, ShopCatalogSection>(definition.ShopCatalogs.Length);
				foreach (var catalog in definition.ShopCatalogs)
				{
					if (!_sections.Remove(catalog, out var section))
					{
						section = Instantiate(sectionTemplate, offers.content);
						section.Bind(catalog, contentsPopup, Buy);
					}
					section.Assign(definition, items);
					sections.Add(catalog, section);
				}
				ClearSections();
				_sections = sections;
				_catalogs = definition.ShopCatalogs;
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

		private void ClearSections()
		{
			_catalogs = null;
			foreach (var section in _sections.Values)
			{
				section.gameObject.SetActive(false);
				Destroy(section.gameObject);
			}
			_sections.Clear();
		}

		private void RefreshOffers(bool checkPrices = false, bool loadPrices = false)
		{
			CancelRefresh();
			if (!isActiveAndEnabled) return;
			if (_save.ActiveAttempt != null)
			{
				gameObject.SetActive(false);
				return;
			}
			if (_loadingItems)
			{
				// First sign-in may finish before the bundled cards have loaded.
				if (loadPrices) LoadPrices();
				return;
			}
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
			_shownBlockReason = _checkout.BlockReason;
			int position = 0;
			foreach (var catalog in _catalogs)
			{
				var section = _sections[catalog];
				if (!section.Refresh(_category, shop, _checkout, _shownBlockReason, _wasOnline, checkPrices)) continue;
				if (section.transform.GetSiblingIndex() != position) section.transform.SetSiblingIndex(position);
				position++;
			}

			diamondOffer.SetAvailability(_economy.CanSpend, !_checkout.Busy);
			int amount = definition.Advertising.ShopDiamonds;
			if (amount != _reward)
			{
				_reward = amount;
				diamondReward.text = amount == 1 ? "Watch ad\n+1 Diamond" : $"Watch ad\n+{amount} Diamonds";
			}
			RefreshEmptyState(position == 0);
			RefreshStatus();
			if (!_openWhenReady) return;
			_openWhenReady = false;
			ShowCatalog();
		}

		private void RefreshEmptyState(bool noOffers)
		{
			if (empty.gameObject.activeSelf != noOffers) empty.gameObject.SetActive(noOffers);
			if (!noOffers) return;
			string message = _category == ShopCategory.Packs ? "No packs are available." :
				_category == ShopCategory.Skins ? "No skins are available." : "No offers are available.";
			if (empty.text != message) empty.text = message;
		}

		private void RefreshStatus()
		{
			string message = _checkout.Status;
			if (status.text != message) status.text = message;
			bool hasMessage = !string.IsNullOrEmpty(message);
			if (status.gameObject.activeSelf != hasMessage) status.gameObject.SetActive(hasMessage);
		}

		private async void Buy(ShopOfferRow row)
		{
			var checkout = _checkout;
			var offer = row.Offer;
			if (checkout.Busy || !isActiveAndEnabled || string.IsNullOrWhiteSpace(row.QuotedPrice) ||
				offer.Kind == PurchaseKind.Iap && checkout.LoadingPrices) return;
			// Grants can change in another catalog before the queued layout refresh.
			if (!_economy.CanSpend || _loadingItems || _catalogs != _economy.Definition.ShopCatalogs)
			{
				RefreshOffers();
				return;
			}
			_analytics?.RecordOfferSelected(offer);
			var purchase = checkout.BuyAsync(offer, row.QuotedPrice, parentalGate);
			if (!purchase.IsCompleted) RefreshOffers();
			await purchase;
			if (this && isActiveAndEnabled && ReferenceEquals(checkout, _checkout))
				RefreshOffers(checkPrices: offer.Kind == PurchaseKind.Iap);
		}
	}
}
