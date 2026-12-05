using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Economy;
using UnityEngine;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
	internal sealed partial class UnityIapService
	{
		private readonly GooglePlaySession _checkout;
		private readonly HashSet<string> _deliveries = new(StringComparer.Ordinal);
		private bool _ordersLoaded, _starting, _disposed;
		private string _purchasingSku;
		public event Action PurchaseDelivered;

		private void ListenForOrders()
		{
			_controller.OnPurchasesFetched += Restored;
			_controller.OnPurchasesFetchFailed += RestoreFailed;
			_controller.OnPurchasePending += Pending;
			_controller.OnPurchaseConfirmed += Confirmed;
			_controller.OnPurchaseFailed += Failed;
			_controller.OnPurchaseDeferred += Deferred;
		}

		public void Dispose()
		{
			_disposed = true;
			Invalidate();
			if (_controller == null) return;
			_controller.OnPurchasesFetched -= Restored;
			_controller.OnPurchasesFetchFailed -= RestoreFailed;
			_controller.OnPurchasePending -= Pending;
			_controller.OnPurchaseConfirmed -= Confirmed;
			_controller.OnPurchaseFailed -= Failed;
			_controller.OnPurchaseDeferred -= Deferred;
		}

		// Capture values before any await. Unity owns and can replace the listing and its metadata.
		internal static (string NativeId, string USku, string Price, string Currency, decimal Amount) Quote(CatalogListing listing) =>
			(listing.id, listing.definition.id, listing.metadata.localizedPriceString,
				listing.metadata.isoCurrencyCode, listing.metadata.localizedPrice);

		public async Task<bool> StartPurchaseAsync(IapOffer offer, string displayedPrice)
		{
			if (_starting || _purchasingSku != null || !_ordersLoaded || _checkout?.IsCurrent != true ||
				string.IsNullOrWhiteSpace(displayedPrice)) return false;
			var shown = SelectedListing(offer);
			if (shown?.metadata.localizedPriceString != displayedPrice) return false;
			var quote = Quote(shown);

			_starting = true;
			try
			{
				// Re-fetch store prices and Remote Catalog even if the display cache hasn't expired.
				_loading = RefreshAsync(restore: false);
				await _loading;
				var listing = SelectedListing(offer);
				if (listing == null || Quote(listing) != quote) return false;

				string catalogListingId = GooglePlayCatalog.CatalogListingId(listing.id);
				string uSku = listing.definition.id;
				string account = await _checkout.PreflightAsync(catalogListingId, uSku);
				if (account == null || !_ordersLoaded || SelectedListing(offer) != listing ||
					Quote(listing) != quote ||
					!_shop.CanPurchase<IapOffer>(catalogListingId, uSku, _player, DateTimeOffset.UtcNow) ||
					_controller.GooglePlayStoreExtendedService == null)
					return false;

				_controller.GooglePlayStoreExtendedService.SetObfuscatedAccountId(account);
				_purchasingSku = uSku;
				_controller.PurchaseProduct(listing.id, GooglePlay.Name);
				return true;
			}
			catch
			{
				_purchasingSku = null;
				throw;
			}
			finally { _starting = false; }
		}

		private void Restored(string store, Orders orders)
		{
			_ordersLoaded = _checkout.IsCurrent;
			foreach (var order in orders.PendingOrders) Pending(store, order);
		}

		private void RestoreFailed(string store, PurchasesFetchFailureDescription failure)
		{
			_ordersLoaded = false;
			Debug.LogWarning("Could not recover Google Play orders. Reload the shop before purchasing.");
		}

		// Both callbacks can report the same paid order. Never recheck the sale window or
		// grant locally. Failed deliveries remain pending for the next FetchPurchases.
		private async void Pending(string store, PendingOrder order)
		{
			try
			{
				if (order.CartOrdered.Items().Any(item => item.Product.uSku == _purchasingSku))
					_purchasingSku = null;
				await DeliverAsync(order, _controller.ConfirmPurchase, _controller.FetchPurchases);
			}
			catch (Exception)
			{
				// SDK errors can contain tokens. Keep provider input and exceptions out of logs.
				Debug.LogWarning("Google Play order processing was interrupted. Refresh purchases.");
			}
		}

		internal async Task DeliverAsync(PendingOrder order, Action<PendingOrder> confirm, Action<string> fetchPurchases)
		{
			if (_disposed || _checkout?.IsCurrent != true || order?.Info.Google?.ObfuscatedAccountId != _checkout.AccountId)
				return;

			var items = order.CartOrdered.Items();
			if (items.Count != 1 || items[0].Quantity != 1) return;
			var product = items[0].Product;
			if (product.catalogListings.Count != 1 ||
				!product.catalogListings.TryGetValue(items[0].CatalogListingId, out var listing) ||
				listing.definition.type is not (ProductType.Consumable or ProductType.NonConsumable) ||
				listing.definition.storeSpecificId != product.uSku || listing.definition.id != product.uSku ||
				GooglePlayCatalog.CatalogListingId(listing.id) is not string catalogListingId) return;

			var receipt = JsonUtility.FromJson<UnifiedReceipt>(order.Info.Receipt);
			if (receipt?.Store != GooglePlay.Name || string.IsNullOrEmpty(receipt.TransactionID) ||
				receipt.TransactionID != order.Info.TransactionID) return;
			string key = Golfie.Economy.ProofHash.Fingerprint(receipt.TransactionID);
			if (!_deliveries.Add(key)) return;
			bool acknowledged = false;
			try
			{
				if (!await _checkout.RedeemAsync(catalogListingId, product.uSku, receipt.Payload))
				{
					Debug.LogWarning("Google Play order still pending. Refresh purchases to retry.");
					return;
				}
				if (_disposed || !_checkout.IsCurrent) return;
				if (listing.definition.type == ProductType.Consumable)
					confirm(order);
				else
				{
					// Play already acknowledged the server's durable grant. A second ack fails.
					// Fetch the ConfirmedOrder and suppress stale pending callbacks this session.
					acknowledged = true;
					fetchPurchases(GooglePlay.Name);
				}
				PurchaseDelivered?.Invoke();
			}
			finally
			{
				if (!acknowledged) _deliveries.Remove(key);
			}
		}

		private void Confirmed(string store, Order order)
		{
			if (order is FailedOrder)
				Debug.LogWarning("Google Play order confirmation failed. Refresh purchases to retry.");
		}

		private void Failed(string store, FailedOrder order)
		{
			_purchasingSku = null;
			Debug.Log($"Google Play purchase ended with {order.FailureReason}.");
		}

		private void Deferred(string store, DeferredOrder order)
		{
			_purchasingSku = null;
			Debug.Log("Google Play purchase is awaiting approval.");
		}
	}
}
