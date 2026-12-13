using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Courses;
using Golfie.Economy;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Golfie.Services
{
    /// <summary>
    /// Stages new Addressables before activation. The embedded map and local item addresses
    /// have already been checked during publication and need no startup I/O.
    /// </summary>
    public sealed class AddressableContent : IContentService
    {
        private readonly EconomyDefinition _bundled;
        private readonly string _homeArea;
        private readonly Dictionary<string, int> _slots = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Item> _items = new(StringComparer.Ordinal);
        private readonly List<AsyncOperationHandle<IList<Item>>> _leases = new();
        private readonly SemaphoreSlim _loading = new(1, 1);
        private ShopCatalogDefinition[] _loadedShops;
        private CourseCatalogDefinition[] _readyMaps;
        private bool _disposed;

        public AddressableContent(EconomyDefinition bundled, string homeArea)
        {
            _bundled = bundled;
            _homeArea = homeArea;
            _readyMaps = bundled.CourseCatalogs;
            foreach (var area in _readyMaps) _slots[area.MapPrefabAddress] = area.Courses.Length;
        }

        public async Task PrepareAsync(EconomyDefinition definition)
        {
            if (!ReferenceEquals(_readyMaps, definition.CourseCatalogs))
            {
                if (!definition.Areas.ContainsKey(_homeArea))
                    throw new InvalidOperationException("The assigned courses are missing the home area.");
                foreach (var area in definition.CourseCatalogs)
                {
                    if (_slots.TryGetValue(area.MapPrefabAddress, out int slots) && slots >= area.Courses.Length)
                        continue;
                    await CheckMapAsync(area);
                }
                _readyMaps = definition.CourseCatalogs;
            }

            if (ReferenceEquals(_loadedShops, definition.ShopCatalogs) ||
                ReferenceEquals(_bundled.ShopCatalogs, definition.ShopCatalogs)) return;
            foreach (string sku in definition.Items.Keys)
            {
                if (_bundled.Items.ContainsKey(sku) || _items.ContainsKey(sku)) continue;
                await LoadShopAsync(definition);
                break;
            }
        }

        private async Task CheckMapAsync(CourseCatalogDefinition area)
        {
            var load = Addressables.LoadAssetAsync<GameObject>(area.MapPrefabAddress);
            try
            {
                var prefab = await load.Task;
                var map = prefab ? prefab.GetComponent<ICourseMap>() : null;
                if (map == null || map.Count < area.Courses.Length)
                    throw new InvalidOperationException("The assigned map cannot display every course.");
                map.ValidateLayout();
                _slots[area.MapPrefabAddress] = map.Count;
            }
            finally
            {
                if (load.IsValid()) Addressables.Release(load);
            }
        }

        public async Task<IReadOnlyDictionary<string, Item>> LoadShopAsync(EconomyDefinition definition)
        {
            // A shop opening during installation joins the same load for shared addresses.
            await _loading.WaitAsync();
            try
            {
                if (_disposed) throw new ObjectDisposedException(nameof(AddressableContent));
                if (ReferenceEquals(_loadedShops, definition.ShopCatalogs)) return _items;
                List<string> missing = null;
                foreach (string sku in definition.Items.Keys)
                    if (!_items.ContainsKey(sku)) (missing ??= new List<string>()).Add(sku);
                if (missing != null) await LoadItemsAsync(missing);
                _loadedShops = definition.ShopCatalogs;
                return _items;
            }
            finally
            {
                _loading.Release();
            }
        }

        private async Task LoadItemsAsync(List<string> addresses)
        {
            var load = Addressables.LoadAssetsAsync<Item>(addresses, null, Addressables.MergeMode.Union, false);
            try
            {
                var assets = await load.Task;
                if (load.Status != AsyncOperationStatus.Succeeded || assets.Count != addresses.Count)
                    throw new InvalidOperationException("One or more shop items are missing.", load.OperationException);
                var expected = new HashSet<string>(addresses, StringComparer.Ordinal);
                foreach (var item in assets)
                {
                    if (!item || !expected.Remove(item.USku))
                        throw new InvalidOperationException("The shop references an invalid or duplicate item.");
                    if (item is Skin skin && !_bundled.Items.ContainsKey(item.USku))
                        await CheckVisualAsync(skin);
                }
                if (_disposed) throw new ObjectDisposedException(nameof(AddressableContent));
                foreach (var item in assets) _items.Add(item.USku, item);
                _leases.Add(load);
            }
            catch
            {
                if (load.IsValid()) Addressables.Release(load);
                throw;
            }
        }

        private static async Task CheckVisualAsync(Skin skin)
        {
            if (skin.Visual == null || !skin.Visual.RuntimeKeyIsValid())
                throw new InvalidOperationException("The assigned skin needs a visual.");
            var load = Addressables.LoadAssetAsync<GameObject>(skin.Visual.RuntimeKey);
            try
            {
                if (!await load.Task) throw new InvalidOperationException("The skin visual is unavailable.");
            }
            finally
            {
                if (load.IsValid()) Addressables.Release(load);
            }
        }

        public void Dispose()
        {
            _disposed = true;
            foreach (var lease in _leases)
                if (lease.IsValid()) Addressables.Release(lease);
            _leases.Clear();
            _items.Clear();
        }
    }
}
