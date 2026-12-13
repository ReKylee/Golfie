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

	public sealed partial class ShopPopup : MonoBehaviour
	{
		[SerializeField, Required] private Popup popup;
		[SerializeField, Required] private ShopOfferRow template;
		[SerializeField, Required] private ShopCatalogSection sectionTemplate;
		[SerializeField, Required] private ShopContentsPopup contentsPopup;
		[SerializeField, Required] private ScrollRect offers;
		[SerializeField, Required] private TMP_Text status;
		[SerializeField, Required] private TMP_Text empty;
		[SerializeField, RequiredListLength(3, 3)] private GameObject[] categoryMarkers;

		[SerializeField, Required] private ParentalGate parentalGate;
		[SerializeField, Required] private Button diamondAd;
		[SerializeField, Required] private TMP_Text diamondReward;

		private IReadOnlyDictionary<string, Item> _presentations;
		private IContentService _content;
		private IAdsService _ads;
		private IAnalyticsService _analytics;
		private int _reward;

		private readonly Dictionary<string, ShopOfferRow> _rows = new(StringComparer.Ordinal);
		private readonly Dictionary<string, ShopCatalogSection> _sections = new(StringComparer.Ordinal);
		private ShopCatalogDefinition[] _catalogs;
		private ISaveService _save;
		private IEconomyService _economy;
		private IIapService _iap;
		private ShopCategory _category;
		private int _loadGeneration;
		private bool _buying, _loadingPrices, _wasOnline, _refreshRequested, _refreshPricesRequested;
		private bool _loadingItems, _openWhenReady;
		private string _message, _shownBlockReason;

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
			_ads?.SetBanner(AdPlacement.ShopBanner, true);
			offers.verticalNormalizedPosition = 1;
		}

		private void OnEnable()
		{
			var save = ServiceProvider.Save;
			var economy = ServiceProvider.Economy;
			var iap = ServiceProvider.Iap;
			// RefreshOffers checks the assignment. A replacement store also invalidates captured quotes.
			if (!ReferenceEquals(_save, save) || !ReferenceEquals(_iap, iap)) ClearRows();
			_content = ServiceProvider.Content;
			_analytics = ServiceProvider.Analytics;
			_ads = ServiceProvider.Ads;
			if (_ads != null) _ads.Changed += RefreshDiamondAd;
			diamondAd.onClick.AddListener(WatchAd);
			_save = save;
			_economy = economy;
			_iap = iap;
			_wasOnline = _save.IsOnline;
			_message = null;
			_save.ProgressChanged += RequestRefresh;
			_save.SessionChanged += RequestRefresh;
			_economy.SaleWindowChanged += RequestRefresh;
			_save.StatusChanged += SaveStatusChanged;
			_iap.PurchaseDelivered += Delivered;
			_iap.StatusChanged += StoreStatusChanged;

			RefreshOffers(loadPrices: true);
		}

		private void OnDisable()
		{
			diamondAd.onClick.RemoveListener(WatchAd);
			if (_ads != null)
			{
				_ads.Changed -= RefreshDiamondAd;
				_ads.SetBanner(AdPlacement.ShopBanner, false);
			}
			_save.ProgressChanged -= RequestRefresh;
			_save.SessionChanged -= RequestRefresh;
			_economy.SaleWindowChanged -= RequestRefresh;
			_save.StatusChanged -= SaveStatusChanged;
			_iap.PurchaseDelivered -= Delivered;
			_iap.StatusChanged -= StoreStatusChanged;

			if (contentsPopup) contentsPopup.Close();
			CancelRefresh();
			_openWhenReady = _loadingPrices = _loadingItems = _refreshPricesRequested = false;
			++_loadGeneration;
		}

		private void RefreshDiamondAd()
		{
			bool visible = _ads?.Available(AdPlacement.Shop) == true && _economy.CanSpend;
			if (diamondAd.gameObject.activeSelf != visible) diamondAd.gameObject.SetActive(visible);
			if (!visible) return;
			diamondAd.interactable = !_ads.IsBusy && !_buying && !_iap.IsBusy;
			int amount = _economy.Definition.Advertising.ShopDiamonds;
			if (amount == _reward) return;
			_reward = amount;
			diamondReward.text = amount == 1 ? "Watch ad\n+1 Diamond" : $"Watch ad\n+{amount} Diamonds";
		}

		private async void WatchAd()
		{
			if (!diamondAd.interactable || !_economy.CanSpend) return;
			diamondAd.interactable = false;
			try { await _ads.ShowAsync(AdPlacement.Shop); }
			catch (Exception) { _message = "Ad unavailable"; }
			if (this && isActiveAndEnabled) RequestRefresh();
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

		private bool InCategory(bool skin) => _category == ShopCategory.All || (_category == ShopCategory.Skins) == skin;

		// Coalesce the store and save notifications from one transaction before layout.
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
			bool reconnected = online && !_wasOnline;
			_wasOnline = online;
			if (reconnected) RefreshOffers(loadPrices: true);
			else if (!_refreshRequested && !_loadingItems)
			{
				if (_shownBlockReason != PurchaseBlockReason(online)) RequestRefresh();
				else RefreshStatus(online);
			}
		}

		private void StoreStatusChanged()
		{
			// A native price lookup can report a store change during RefreshOffers.
			_refreshPricesRequested = true;
			RequestRefresh();
		}

		private void Delivered()
		{
			_message = "Purchase delivered";
			RequestRefresh();
		}

		private void RefreshEmptyState(bool noOffers)
		{
			if (empty.gameObject.activeSelf != noOffers) empty.gameObject.SetActive(noOffers);
			string emptyMessage = _category == ShopCategory.Packs ? "No packs are available." :
				_category == ShopCategory.Skins ? "No skins are available." : "No offers are available.";
			if (empty.text != emptyMessage) empty.text = emptyMessage;
		}

		private void RefreshStatus(bool online)
		{
			string message = !online ? "Reconnect to purchase." :
				_save.NeedsReview || _save.IsSyncing || _save.PendingCount > 0 ? _save.SyncMessage :
				_buying ? "Checking offer..." : !string.IsNullOrWhiteSpace(_iap.StatusMessage) ? _iap.StatusMessage :
				_loadingPrices ? "Checking store prices..." : _message;
			if (status.text != message) status.text = message;
			bool hasMessage = !string.IsNullOrEmpty(message);
			if (status.gameObject.activeSelf != hasMessage) status.gameObject.SetActive(hasMessage);
		}

		private string PurchaseBlockReason(bool online)
		{
			if (!online) return "Connect to purchase";
			if (_save.Session == null) return "Sign in to purchase";
			if (_save.NeedsReview) return "Sync progress first";
			if (_save.IsSyncing || _save.PendingCount > 0) return "Syncing progress";
			if (_save.ActiveAttempt != null) return "Finish your round first";
			if (_buying || _iap.IsBusy) return "Checkout in progress";
			return null;
		}

		private string UnavailableReason(ShopOfferRow row, OfferAvailability state, ShopEligibility shop)
		{
			if (state == OfferAvailability.Owned) return "Owned";
			if (state == OfferAvailability.LimitReached) return "Item limit reached";
			if (state == OfferAvailability.InsufficientFunds) return row.MissingBalanceReason(shop.Coins, shop.Diamonds);
			if (row.Offer.Kind != PurchaseKind.Iap) return null;
			if (_loadingPrices) return "Connecting to store";
			return string.IsNullOrWhiteSpace(row.QuotedPrice) ? "Store item unavailable" : null;
		}
	}
}
