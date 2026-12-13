using System;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Economy;
using Golfie.Purchasing;
using Golfie.Save;
using UnityEngine;

namespace Golfie.UI
{
	/// <summary>
	/// Keeps the quote and checkout state for one open shop. A new assignment retires
	/// unfinished prompts. The store continues to recover orders that reached checkout.
	/// </summary>
	internal sealed class ShopCheckout
	{
		private readonly ISaveService _save;
		private readonly IShopEconomy _economy;
		private readonly IIapService _store;
		private readonly bool _localOnly;
		private bool _buying;
		private int _generation;
		private string _message;

		internal ShopCheckout(ISaveService save, IShopEconomy economy, IIapService store, bool localOnly)
		{
			_save = save;
			_economy = economy;
			_store = store;
			_localOnly = localOnly;
		}

		internal bool LoadingPrices { get; private set; }
		internal bool Busy => _buying || _store.IsBusy;

		internal string BlockReason
		{
			get
			{
				if (_localOnly) return "Browse only";
				if (!_save.IsOnline) return "Connect to purchase";
				if (_save.Session == null) return "Sign in to purchase";
				if (_save.NeedsReview) return "Sync progress first";
				if (_save.IsSyncing || _save.PendingCount > 0) return "Syncing progress";
				return Busy ? "Checkout in progress" : null;
			}
		}

		internal string Status => _localOnly ? "Local play • Browse only" : !_save.IsOnline ? "Reconnect to purchase." :
			_save.NeedsReview || _save.IsSyncing || _save.PendingCount > 0 ? _save.SyncMessage :
			_buying ? "Checking offer..." : _message != null ? _message :
			!string.IsNullOrWhiteSpace(_store.StatusMessage) ? _store.StatusMessage :
			LoadingPrices ? "Checking store prices..." : null;

		internal void ReportAd(bool displayed) => _message = displayed ? null : "Ad unavailable. Try again later.";

		internal void StoreStatusChanged() => _message = null;

		internal void Invalidate()
		{
			_generation++;
			LoadingPrices = false;
			_message = null;
		}

		internal async Task<bool> LoadPricesAsync()
		{
			if (!_save.IsOnline || _save.Session == null || LoadingPrices) return false;
			int generation = _generation;
			LoadingPrices = true;
			try { await _store.LoadAsync(); }
			catch (Exception error) { Debug.LogWarning($"Store prices unavailable: {error.GetBaseException().Message}"); }
			if (generation != _generation) return false;
			LoadingPrices = false;
			return true;
		}

		internal string Price(OfferDefinition offer, ShopOfferRow row, bool online, bool refresh)
		{
			if (offer.Kind == PurchaseKind.Wallet) return row ? row.QuotedPrice : WalletPrice(offer);
			return !LoadingPrices && online && (refresh || !row || !row.gameObject.activeSelf)
				? _store.LocalizedPrice(offer) : row ? row.QuotedPrice : null;
		}

		private static string WalletPrice(OfferDefinition offer)
		{
			if (offer.CoinsPrice <= 0) return $"{offer.DiamondsPrice:N0} Diamonds";
			if (offer.DiamondsPrice <= 0) return $"{offer.CoinsPrice:N0} Coins";
			return $"{offer.CoinsPrice:N0} Coins + {offer.DiamondsPrice:N0} Diamonds";
		}

		internal async Task BuyAsync(OfferDefinition offer, string price, ParentalGate gate)
		{
			int generation = _generation;
			string version = _economy.Definition.Version;
			_buying = true;
			_message = null;
			string result = null;
			try
			{
				if (offer.Kind == PurchaseKind.Iap)
				{
					if (!await gate.AuthorizeAsync() || generation != _generation) return;
					if (!await _store.StartPurchaseAsync(offer, price, version)) result = "Offer changed or unavailable";
				}
				else
				{
					var response = await _economy.BuyAsync(offer);
					result = response.Status == CommandStatus.Applied ? "Purchase delivered" :
						response.Status == CommandStatus.Pending ? "Reconnect to check the purchase" :
						"This offer is unavailable. Check your balance and try again.";
				}
			}
			catch (Exception) { result = "Could not complete checkout"; }
			finally
			{
				_buying = false;
				if (generation == _generation) _message = result;
			}
		}
	}
}
