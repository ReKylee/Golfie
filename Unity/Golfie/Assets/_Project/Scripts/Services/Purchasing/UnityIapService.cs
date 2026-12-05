using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Economy;
using Golfie.Save;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine.Purchasing;

namespace Golfie.Purchasing
{
	internal sealed partial class UnityIapService : IIapService
	{
		// Limit reuse if the shop stays open without a lifecycle or targeting change.
		private const double MaxPriceAgeSeconds = 5 * 60;
		private double _expiresAt;
		private readonly Func<Shop> _currentShop;
		private readonly ISaveReader _player;
		private Shop _shop;
		private IAuthenticationService _auth;
		private PurchasingController _controller;
		private Task<int> _loading;
		private CatalogAudience _audience;
		private Dictionary<IapOffer, string> _nativeIds;

		public UnityIapService(Func<Shop> currentShop, ISaveReader player, GooglePlaySession checkout = null)
		{
			_currentShop = currentShop;
			_player = player;
			_checkout = checkout;
		}

		public void Invalidate()
		{
			_nativeIds = null;
			_ordersLoaded = false;
			if (_auth == null) return;
			_auth.SignedOut -= Invalidate;
			_auth.Expired -= Invalidate;
			_auth = null;
			_controller.OnStoreDisconnected -= OnDisconnected;
			_controller.OnProductsFetched -= ClearPrices;
		}

		// A different caller can replace Unity's shared store data. Require our own fresh match.
		private void ClearPrices(string store, List<Product> products) => _nativeIds = null;

		private void OnDisconnected(string store, StoreConnectionFailureDescription failure) => Invalidate();

		public Task<int> LoadAsync() =>
			_loading is { IsCompleted: false } ? _loading : _loading = RefreshAsync();

		private async Task<int> RefreshAsync(bool restore = true)
		{
			if (_disposed) throw new ObjectDisposedException(nameof(UnityIapService));
			if (restore) Invalidate();
			else _nativeIds = null;
			if (_checkout?.IsCurrent != true || UnityIAPServices.GetDefaultStore() != GooglePlay.Name)
				return 0;
			if (UnityServices.State != ServicesInitializationState.Initialized || !AuthenticationService.Instance.IsAuthorized)
				throw new InvalidOperationException("Sign in to Unity Services before loading the IAP catalog.");

			string store = GooglePlay.Name;
			if (_controller == null)
			{
				_controller = new PurchasingController(store);
				ListenForOrders();
			}
			if (restore)
			{
				_shop = _currentShop();
				_auth = AuthenticationService.Instance;
				_audience = new CatalogAudience(_auth.PlayerId, _auth.Targeting.ReleaseId, _auth.Targeting.VariantTags);
				_auth.SignedOut += Invalidate;
				_auth.Expired += Invalidate;
				_controller.OnStoreDisconnected += OnDisconnected;
				_controller.OnProductsFetched += ClearPrices;
			}
			_expiresAt = UnityEngine.Time.realtimeSinceStartupAsDouble + MaxPriceAgeSeconds;
			var remote = new RemoteCatalogProvider();
			var result = await remote.FetchRemoteCatalog();
			if (!result.Success)
				throw new InvalidOperationException("Could not load the Unity IAP Remote Catalog.", result.Exception);
			RequireCurrentSession();

			// Fetch retired listings too. Unity needs their definitions to classify pending orders.
			var definitions = GooglePlayCatalog.FilterDefinitions(remote.GetProducts(store));

			if (_controller.GetConnectionState(store) != ConnectionState.Connected)
				await _controller.Connect(store);
			RequireCurrentSession();
			if (_controller.GetConnectionState(store) != ConnectionState.Connected)
				throw new InvalidOperationException($"Cannot connect to {store}.");

			var products = definitions.Count == 0 ? new List<Product>() : await FetchAsync(store, definitions);
			RequireCurrentSession();
			_nativeIds = GooglePlayCatalog.FetchedIds(_shop, definitions, products);
			if (restore) _controller.FetchPurchases(store);
			return _nativeIds.Count;
		}

		private bool IsCurrentSession() =>
			_auth != null && _auth.IsAuthorized && _checkout.IsCurrent && UnityEngine.Time.realtimeSinceStartupAsDouble < _expiresAt &&
			_shop == _currentShop() &&
			_audience.Matches(_auth.PlayerId, _auth.Targeting.ReleaseId, _auth.Targeting.VariantTags);

		private void RequireCurrentSession()
		{
			if (!IsCurrentSession())
				throw new InvalidOperationException("The IAP session changed or expired during the refresh. Reload the catalog.");
		}

		private async Task<List<Product>> FetchAsync(string store, List<ProductDefinition> definitions)
		{
			// Unity reports successful products first, then any missing subset.
			var fetch = new TaskCompletionSource<List<Product>>(TaskCreationOptions.RunContinuationsAsynchronously);
			void Loaded(string _, List<Product> products) => fetch.TrySetResult(products);
			void Failed(string _, ProductFetchFailed failure) =>
				fetch.TrySetException(new InvalidOperationException(failure.FailureReason));
			void Disconnected(string _, StoreConnectionFailureDescription failure) =>
				fetch.TrySetException(new InvalidOperationException($"Disconnected from {store}."));

			_controller.OnProductsFetched += Loaded;
			_controller.OnProductsFetchFailed += Failed;
			_controller.OnStoreDisconnected += Disconnected;
			try
			{
				_controller.FetchProducts(definitions, store);
				return await fetch.Task;
			}
			finally
			{
				_controller.OnProductsFetched -= Loaded;
				_controller.OnProductsFetchFailed -= Failed;
				_controller.OnStoreDisconnected -= Disconnected;
			}
		}

		public string LocalizedPrice(IapOffer offer) => SelectedListing(offer)?.metadata.localizedPriceString;

		private CatalogListing SelectedListing(IapOffer offer)
		{
			if (_nativeIds == null || offer == null) return null;
			if (!IsCurrentSession() || _controller.GetConnectionState(GooglePlay.Name) != ConnectionState.Connected)
			{
				Invalidate();
				return null;
			}
			if (!_shop.TryGetAvailableOffer<IapOffer>(offer.CatalogListingId, offer.USku, _player,
					DateTimeOffset.UtcNow, out var current) || current != offer || !current.Item.ContentAvailable ||
				!_nativeIds.TryGetValue(offer, out var nativeId))
				return null;

			var product = _controller.GetProductByCatalogListingId(nativeId, GooglePlay.Name);
			return GooglePlayCatalog.CurrentListing(offer, nativeId, product);
		}
	}

	// Authentication can reassign the same player when it refreshes the access token.
	internal readonly struct CatalogAudience
	{
		private readonly string _player;
		private readonly string _release;
		private readonly string[] _tags;

		public CatalogAudience(string player, string release, string[] tags)
		{
			_player = player;
			_release = release;
			_tags = tags?.ToArray() ?? Array.Empty<string>();
		}

		public bool Matches(string player, string release, string[] tags) =>
			_player == player && _release == release && _tags.SequenceEqual(tags ?? Array.Empty<string>());
	}
}
