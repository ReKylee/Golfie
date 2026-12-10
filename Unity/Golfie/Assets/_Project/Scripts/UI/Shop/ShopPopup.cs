using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Purchasing;
using Golfie.Save;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;

namespace Golfie.UI
{
	public sealed class ShopPopup : MonoBehaviour
	{
		[SerializeField, Required] private Popup popup;
		[SerializeField, Required] private ShopOfferRow template;
		[SerializeField, Required] private ScrollRect offers;
		[SerializeField, Required] private TMP_Text status;
		[SerializeField, Required] private TMP_Text empty;
		[SerializeField, RequiredListLength(3, 3)] private GameObject[] categoryMarkers;

		private readonly Dictionary<string, Item> _presentations = new(StringComparer.Ordinal);
		private readonly Dictionary<string, ShopOfferRow> _rows = new(StringComparer.Ordinal);
		private AsyncOperationHandle<IList<Item>> _itemLoad;
		private EconomyIndex _index;
		private ISaveService _save;
		private IEconomyService _economy;
		private IIapService _iap;
		private int _loadGeneration, _category;
		private float _nextWindowCheck;
		private bool _buying, _loadingPrices, _wasOnline, _refreshRequested, _refreshPricesRequested, _refreshing;
		private string _message;

		public void Open()
		{
			if (ServiceProvider.Save.ActiveAttempt != null) return;
			popup.Open();
			offers.verticalNormalizedPosition = 1;
			StoreStatusChanged();
		}

		private void OnEnable()
		{
			_save = ServiceProvider.Save;
			_economy = ServiceProvider.Economy;
			_iap = ServiceProvider.Iap;
			_wasOnline = _save.IsOnline;
			_message = null;
			_save.ProgressChanged += RequestRefresh;
			_save.SessionChanged += RequestRefresh;
			_save.StatusChanged += SaveStatusChanged;
			_iap.PurchaseDelivered += Delivered;
			_iap.StatusChanged += StoreStatusChanged;
			RefreshOffers(true);
		}

		private void OnDisable()
		{
			_save.ProgressChanged -= RequestRefresh;
			_save.SessionChanged -= RequestRefresh;
			_save.StatusChanged -= SaveStatusChanged;
			_iap.PurchaseDelivered -= Delivered;
			_iap.StatusChanged -= StoreStatusChanged;
			ReleaseItems();
		}

		private void Update()
		{
			if (!_refreshRequested && !_refreshPricesRequested && Time.unscaledTime < _nextWindowCheck) return;
			// Timed catalogs can open or close while the player is browsing.
			RefreshOffers(_refreshPricesRequested);
		}

		private void OnApplicationPause(bool paused)
		{
			if (!paused && isActiveAndEnabled) LoadPrices();
		}

		public void SelectCategory(int category)
		{
			if ((uint)category >= (uint)categoryMarkers.Length) return;
			_category = category;
			for (int i = 0; i < categoryMarkers.Length; i++) categoryMarkers[i].SetActive(i == category);
			RefreshOffers(false);
			offers.verticalNormalizedPosition = 1;
		}

		private bool InCategory(bool skin) => _category == 0 || (_category == 1) == skin;

		private void RequestRefresh() => _refreshRequested = true;

		private void SaveStatusChanged()
		{
			bool reconnected = _save.IsOnline && !_wasOnline;
			_wasOnline = _save.IsOnline;
			RequestRefresh();
			RefreshLabels();
			if (reconnected) LoadPrices();
		}

		private async void LoadPrices()
		{
			if (!_save.IsOnline || _loadingPrices) return;
			int generation = _loadGeneration;
			_loadingPrices = true;
			RefreshOffers(false);
			// Refreshing a changed assignment starts its own price load with the new generation.
			if (!this || !isActiveAndEnabled || generation != _loadGeneration) return;
			try { await _iap.LoadAsync(); }
			catch (Exception error) { Debug.LogWarning($"Store prices unavailable: {error.GetBaseException().Message}"); }
			if (!this || !isActiveAndEnabled || generation != _loadGeneration) return;
			_loadingPrices = false;
			RefreshOffers(true);
		}

		private void LoadItems(EconomyIndex index)
		{
			ReleaseItems();
			_index = index;
			if (index == null || index.Items.Count == 0) return;
			int generation = _loadGeneration;
			_itemLoad = Addressables.LoadAssetsAsync<Item>(index.Items.Keys, null, Addressables.MergeMode.Union, false);
			_itemLoad.Completed += operation =>
			{
				if (!this || !isActiveAndEnabled || generation != _loadGeneration ||
					!ReferenceEquals(index, _economy.Config.CurrentIndex)) return;
				if (operation.Result != null)
					foreach (var item in operation.Result)
					{
						if (!item || _economy.Config.FindItemDefinition(item.USku) == null ||
							item is Skin skin && (skin.Visual == null || !skin.Visual.RuntimeKeyIsValid())) continue;
						if (_presentations.TryGetValue(item.USku, out var previous) && previous != item)
							_presentations[item.USku] = null;
						else _presentations.TryAdd(item.USku, item);
					}
				if (operation.Status != AsyncOperationStatus.Succeeded)
				{
					_message = "Some shop items could not load. Reopen to retry.";
					Debug.LogWarning("Could not load every shop item. Reopen the shop to retry.");
				}
				RefreshOffers(true);
			};
		}

		private void ReleaseItems()
		{
			++_loadGeneration;
			ClearRows();
			_presentations.Clear();
			_index = null;
			_loadingPrices = false;
			if (_itemLoad.IsValid()) Addressables.Release(_itemLoad);
			_itemLoad = default;
		}

		private void StoreStatusChanged()
		{
			// Reading an expired native price can synchronously invalidate the store's status.
			_refreshPricesRequested = true;
			RefreshLabels();
		}

		private void Delivered()
		{
			_message = "Purchase delivered";
			RequestRefresh();
			RefreshLabels();
		}

		private static string WalletPrice(OfferDefinition offer)
		{
			if (offer.CoinsPrice <= 0) return $"{offer.DiamondsPrice:N0} Diamonds";
			if (offer.DiamondsPrice <= 0) return $"{offer.CoinsPrice:N0} Coins";
			return $"{offer.CoinsPrice:N0} Coins + {offer.DiamondsPrice:N0} Diamonds";
		}

		private string Price(OfferDefinition offer) => offer.Kind switch
		{
			PurchaseKind.Iap => _iap.LocalizedPrice(offer),
			PurchaseKind.Wallet => WalletPrice(offer),
			_ => null
		};

		private void ClearRows()
		{
			foreach (var row in _rows.Values) Retire(row);
			_rows.Clear();
		}

		private static void Retire(ShopOfferRow row)
		{
			// A price change between pointer down and up must retire the old button.
			row.gameObject.SetActive(false);
			Destroy(row.gameObject);
		}

		private void RefreshOffers(bool checkPrices)
		{
			if (!isActiveAndEnabled) return;
			if (_refreshing)
			{
				_refreshRequested = true;
				_refreshPricesRequested |= checkPrices;
				return;
			}
			checkPrices |= _refreshPricesRequested;
			_refreshRequested = _refreshPricesRequested = false;
			_nextWindowCheck = Time.unscaledTime + 1f;
			_refreshing = true;
			try
			{
				if (!ReferenceEquals(_index, _economy.Config.CurrentIndex))
				{
					LoadItems(_economy.Config.CurrentIndex);
					LoadPrices();
				}
				string storeState = !_save.IsOnline ? "Offline" :
					_save.NeedsReview ? "Sync required" :
					_save.IsSyncing || _save.PendingCount > 0 ? "Syncing" :
					_loadingPrices ? "Connecting" : "Unavailable";
				bool canBuy = !_buying && !_iap.IsBusy;
				int position = 0;
				if (_index != null && _presentations.Count > 0)
				foreach (var catalog in _index.Definition.Catalogs)
					foreach (var offer in catalog.Offers)
					{
						bool visible = _presentations.TryGetValue(offer.USku, out var item) && item && InCategory(item is Skin);
						var availability = visible ? _economy.GetOfferAvailability(offer) : OfferAvailability.Closed;
						_rows.TryGetValue(offer.CatalogListingId, out var row);
						if (availability == OfferAvailability.Closed)
						{
							if (row)
							{
								Retire(row);
								_rows.Remove(offer.CatalogListingId);
							}
							continue;
						}
						string quote = !row || checkPrices ? Price(offer) : row.QuotedPrice;
						if (row && !row.Matches(offer, quote))
						{
							Retire(row);
							_rows.Remove(offer.CatalogListingId);
							row = null;
						}
						if (!row)
						{
							int version = _index.Definition.Version;
							string listing = offer.CatalogListingId, sku = offer.USku;
							row = Instantiate(template, offers.content);
							var buttonRow = row;
							row.Bind(item, _economy.Config.FindItemDefinition(sku), offer, quote, () =>
							{
								if (buttonRow && buttonRow.isActiveAndEnabled) Buy(offer, listing, sku, quote, version);
							});
							_rows.Add(listing, row);
						}
						row.ShowEligibility(canBuy && (!_loadingPrices || offer.Kind != PurchaseKind.Iap) &&
							availability == OfferAvailability.Purchasable,
							row.IsSkin && _save.Load(row.OwnershipKey) > 0, storeState);
						if (row.transform.GetSiblingIndex() != position) row.transform.SetSiblingIndex(position);
						position++;
					}
				RefreshLabels();
			}
			finally { _refreshing = false; }
		}

		private void RefreshLabels()
		{
			if (!isActiveAndEnabled) return;
			bool noOffers = _rows.Count == 0;
			if (empty.gameObject.activeSelf != noOffers) empty.gameObject.SetActive(noOffers);
			string emptyMessage = _itemLoad.IsValid() && !_itemLoad.IsDone ? "Opening the collection…" :
				_category == 2 ? "No packs are available in this collection." :
				"No offers are available in this collection.";
			if (empty.text != emptyMessage) empty.text = emptyMessage;
			string message = !_save.IsOnline ? "Offline · Browse your collection. Reconnect to shop." :
				_save.NeedsReview || _save.IsSyncing || _save.PendingCount > 0 ? _save.SyncMessage :
				_buying ? "Checking offer…" : !string.IsNullOrWhiteSpace(_iap.StatusMessage) ? _iap.StatusMessage :
				_loadingPrices ? "Checking store prices…" : _message ?? "Choose something for your next round.";
			if (status.text != message) status.text = message;
		}

		private async void Buy(OfferDefinition offer, string listing, string sku, string price, int version)
		{
			if (_buying || !isActiveAndEnabled || string.IsNullOrWhiteSpace(price)) return;
			if (!_economy.CanSpend) { RefreshOffers(false); return; }
			_buying = true;
			int generation = _loadGeneration;
			var economy = _economy;
			var iap = _iap;
			RefreshOffers(false);
			string result = "Offer changed or unavailable";
			try
			{
				var assigned = economy.Config.FindOffer(listing);
				if (version != economy.Config.Definition?.Version || !ReferenceEquals(assigned, offer) ||
					offer.CatalogListingId != listing || offer.USku != sku ||
					economy.GetOfferAvailability(offer) != OfferAvailability.Purchasable) return;
				if (offer.Kind == PurchaseKind.Iap)
				{
					if (await iap.StartPurchaseAsync(offer, price, version)) result = "Checkout opened";
				}
				else if (offer.Kind == PurchaseKind.Wallet && price == WalletPrice(assigned))
				{
					var response = await economy.BuyAsync(offer);
					result = response.Status == CommandStatus.Applied ? "Purchase delivered" :
						response.Status == CommandStatus.Pending ? "Reconnect to check the purchase" :
						"This offer is unavailable. Check your balance and try again.";
				}
			}
			catch (Exception) { result = "Could not complete checkout"; }
			finally
			{
				_buying = false;
				if (this && isActiveAndEnabled)
				{
					if (generation == _loadGeneration) _message = result;
					RefreshOffers(true);
				}
			}
		}
	}
}
