using System;
using Golfie.Contracts;
using UnityEngine;

namespace Golfie.UI
{
	public sealed partial class ShopPopup
	{
		private async void LoadPrices()
		{
			if (!_save.IsOnline || _save.Session == null || _loadingPrices) return;
			int generation = _loadGeneration;
			_loadingPrices = true;
			try { await _iap.LoadAsync(); }
			catch (Exception error) { Debug.LogWarning($"Store prices unavailable: {error.GetBaseException().Message}"); }
			if (!this || !isActiveAndEnabled || generation != _loadGeneration) return;
			_loadingPrices = false;
			_refreshPricesRequested = true;
			RequestRefresh();
		}

		private static string WalletPrice(OfferDefinition offer)
		{
			if (offer.CoinsPrice <= 0) return $"{offer.DiamondsPrice.ToString("N0")} Diamonds";
			if (offer.DiamondsPrice <= 0) return $"{offer.CoinsPrice.ToString("N0")} Coins";
			return $"{offer.CoinsPrice.ToString("N0")} Coins + {offer.DiamondsPrice.ToString("N0")} Diamonds";
		}

		private async void Buy(OfferDefinition offer, string price)
		{
			if (_buying || _iap.IsBusy || !isActiveAndEnabled || string.IsNullOrWhiteSpace(price) ||
				offer.Kind == PurchaseKind.Iap && _loadingPrices) return;
			// Grants can change in another catalog before the queued layout refresh.
			if (!_economy.CanSpend || _loadingItems || _catalogs != _economy.Definition.ShopCatalogs)
			{
				RefreshOffers();
				return;
			}
			_buying = true;
			int generation = _loadGeneration;
			var economy = _economy;
			var iap = _iap;
			string version = economy.Definition.Version;
			_analytics?.RecordOfferSelected(offer);
			RefreshOffers();
			string result = "Offer changed or unavailable";
			try
			{
				if (offer.Kind == PurchaseKind.Iap)
				{
					if (!await parentalGate.AuthorizeAsync())
					{
						result = null;
						return;
					}
					if (!this || generation != _loadGeneration) return;
					if (await iap.StartPurchaseAsync(offer, price, version)) result = "Checkout opened";
				}
				else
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
					RefreshOffers(checkPrices: offer.Kind == PurchaseKind.Iap);
				}
			}
		}
	}
}
