using System;
using System.Linq;
using Golfie.Economy;
using Golfie.Save;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;

namespace Golfie.UI
{
	public sealed class ShopPopup : MonoBehaviour
	{
		[SerializeField, Required] private Popup popup;
		[SerializeField, Required] private ShopOfferRow template;
		[SerializeField, Required] private UnityEngine.UI.ScrollRect offers;
		[SerializeField, Required] private TMP_Text wallet;
		[SerializeField, Required] private TMP_Text status;

		private bool _buying;
		private bool Connected => ServiceProvider.Economy is not ServerEconomyService server ||
			server.Online && !server.NeedsReview;

		public void Open()
		{
			if (!Connected) return;
			if (ServiceProvider.Save.Load(SaveKeys.LastReceipt).Attempt.Id != Guid.Empty) return;
			popup.Open();
			offers.verticalNormalizedPosition = 1;
		}

		private void OnEnable()
		{
			ServiceProvider.Save.ProgressChanged += Refresh;
			ServiceProvider.Iap.PurchaseDelivered += Delivered;
			LoadPrices();
		}

		private void OnDisable()
		{
			ServiceProvider.Save.ProgressChanged -= Refresh;
			ServiceProvider.Iap.PurchaseDelivered -= Delivered;
		}

		private void OnApplicationPause(bool paused)
		{
			if (!paused && isActiveAndEnabled) LoadPrices();
		}

		private async void LoadPrices()
		{
			status.text = "Checking store prices...";
			int count = 0;
			try
			{
				var loading = ServiceProvider.Iap.LoadAsync();
				if (!loading.IsCompleted) Refresh();
				count = await loading;
			}
			catch (Exception)
			{
				Debug.LogWarning("Could not load store prices. Reopen the shop to retry.");
			}
			if (!this || !isActiveAndEnabled) return;
			status.text = count == 0 ? "Store offers unavailable" : "Swipe to see more offers";
			Refresh();
		}

		private void Delivered()
		{
			status.text = "Purchase delivered";
			Refresh();
		}

		private static string WalletPrice(WalletOffer offer) => string.Join(" + ", offer.Prices);

		private void Refresh()
		{
			if (_buying) return;
			var save = ServiceProvider.Save;
			var rules = ServiceProvider.Config.Economy;
			int version = rules.Version;
			var now = DateTimeOffset.UtcNow;
			wallet.text = $"{save.LoadBalance(CurrencyType.Coins)}    |    {save.LoadBalance(CurrencyType.Diamonds)}";

			// Replace buttons so a price change between pointer down and up cannot select a new quote.
			foreach (Transform row in offers.content)
			{
				row.gameObject.SetActive(false);
				Destroy(row.gameObject);
			}
			foreach (var offer in rules.Shop.AvailableOffers(save, now).OrderByDescending(o => o is IapOffer))
			{
				string listing = offer.CatalogListingId;
				string sku = offer.USku;
				string price = offer switch
				{
					IapOffer iap => ServiceProvider.Iap.LocalizedPrice(iap),
					WalletOffer local => WalletPrice(local),
					_ => null
				};
				if (string.IsNullOrWhiteSpace(price)) continue;
				bool eligible = rules.Shop.CanPurchase(offer, save, now);
				bool owned = offer.Item is Skin && save.Load(SaveKeys.ItemCount(sku)) > 0;
				var row = Instantiate(template, offers.content);
				row.Bind(offer, owned ? "Owned" : price, eligible, () =>
				{
					if (row && row.isActiveAndEnabled) Buy(offer, listing, sku, price, version);
				});
			}
		}

		private async void Buy(ShopOffer offer, string listing, string sku, string price, int version)
		{
			if (_buying || !isActiveAndEnabled) return;
			if (!Connected)
			{
				status.text = "Sync your account before shopping";
				return;
			}
			_buying = true;
			status.text = "Checking offer...";
			string result = "Offer changed or unavailable";
			try
			{
				var save = ServiceProvider.Save;
				var rules = ServiceProvider.Config.Economy;
				if (version != rules.Version || offer.CatalogListingId != listing || offer.USku != sku ||
					!rules.Shop.CanPurchase(offer, save, DateTimeOffset.UtcNow)) return;
				if (offer is IapOffer iap)
				{
					if (await ServiceProvider.Iap.StartPurchaseAsync(iap, price))
						result = "Checkout opened";
				}
				else if (offer is WalletOffer local && price == WalletPrice(local))
				{
					var request = EconomyRequest.Buy(rules, save.Load(SaveKeys.LastReceipt), local);
					var receipt = await ServiceProvider.Economy.ExecuteAsync(request);
					if (receipt.Status == EconomyStatus.Applied) result = "Purchase delivered";
					else if (!Connected) result = "Reconnect to check the purchase";
				}
			}
			catch (Exception)
			{
				result = "Could not complete checkout";
			}
			finally
			{
				_buying = false;
				if (this && isActiveAndEnabled)
				{
					status.text = result;
					Refresh();
				}
			}
		}
	}
}
