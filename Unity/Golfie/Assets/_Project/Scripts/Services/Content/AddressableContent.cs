using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Courses;
using Golfie.Economy;
using Golfie.Save;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Golfie.Services
{
    /// <summary>
    /// Stages new Addressables before activation. The embedded map and local item addresses
    /// have already been checked during publication and need no startup I/O.
    /// </summary>
    public sealed class AddressableContent<TMap> : IContentService where TMap : Component, ICourseMap
    {
        private readonly EconomyDefinition _bundled;
        private readonly string _homeArea;
        private readonly Dictionary<string, int> _slots = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Item> _items = new(StringComparer.Ordinal);
        private readonly SemaphoreSlim _loading = new(1, 1);
        private HashSet<string> _offSale;
        private EconomyDefinition _displayed, _prepared;
        private CourseCatalogDefinition[] _readyMaps;
        private bool _disposed;

        public AddressableContent(EconomyDefinition bundled, string homeArea)
        {
            _bundled = _prepared = bundled;
            _homeArea = homeArea;
            _readyMaps = bundled.CourseCatalogs;
            foreach (var area in _readyMaps) _slots[area.MapPrefabAddress] = area.Courses.Length;
        }

        public async Task PrepareAsync(EconomyDefinition definition, IReadOnlyDictionary<string, int> progress,
            bool allowDownload)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(AddressableContent<TMap>));
            if (!ReferenceEquals(_readyMaps, definition.CourseCatalogs))
            {
                if (!definition.Areas.ContainsKey(_homeArea))
                    throw new InvalidOperationException("The assigned courses are missing the home area.");
                foreach (var area in definition.CourseCatalogs)
                {
                    if (_slots.TryGetValue(area.MapPrefabAddress, out int slots) && slots >= area.Courses.Length)
                        continue;
                    if (!allowDownload) await RequireInstalledAsync(Addressables.GetDownloadSizeAsync(area.MapPrefabAddress));
                    await CheckMapAsync(area);
                }
                if (_disposed) throw new ObjectDisposedException(nameof(AddressableContent<TMap>));
                _readyMaps = definition.CourseCatalogs;
            }

            // The protected checkpoint owns quantities. Only extra presentation addresses outlive a sale.
            HashSet<string> offSale = null;
            foreach (var pair in progress)
                if (pair.Value > 0 && SaveKeys.ItemSku(pair.Key) is { } sku && !definition.ShopContent.Contains(sku))
                    (offSale ??= new HashSet<string>(StringComparer.Ordinal)).Add(sku);

            if (ReferenceEquals(_prepared.ShopCatalogs, definition.ShopCatalogs) &&
                (offSale == null ? _offSale == null : _offSale != null && offSale.SetEquals(_offSale))) return;
            await LoadItemsAsync(definition, staging: true, allowDownload, offSale);
        }

        // Size zero means all required bundles are already available locally.
        private static async Task RequireInstalledAsync(AsyncOperationHandle<long> size)
        {
            try
            {
                if (await size.Task != 0 || size.Status != AsyncOperationStatus.Succeeded)
                    throw new InvalidOperationException("The selected content is not installed.", size.OperationException);
            }
            finally
            {
                if (size.IsValid()) Addressables.Release(size);
            }
        }

        private async Task CheckMapAsync(CourseCatalogDefinition area)
        {
            var load = Addressables.LoadAssetAsync<GameObject>(area.MapPrefabAddress);
            try
            {
                var prefab = await load.Task;
                var map = prefab ? prefab.GetComponent<TMap>() : null;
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
            if (_disposed) throw new ObjectDisposedException(nameof(AddressableContent<TMap>));
            if (!ReferenceEquals(_displayed?.ShopCatalogs, definition.ShopCatalogs))
                await LoadItemsAsync(definition, staging: false, allowDownload: false);
            return _items;
        }

        private async Task LoadItemsAsync(EconomyDefinition definition, bool staging, bool allowDownload,
            HashSet<string> offSale = null)
        {
            // Shop presentation and installation share addresses, but a new assignment must not
            // release assets still displayed by the previous shop.
            await _loading.WaitAsync();
            try
            {
                if (_disposed) throw new ObjectDisposedException(nameof(AddressableContent<TMap>));
                List<string> missing = null;
                foreach (string sku in definition.ShopContent)
                {
                    if (_items.ContainsKey(sku) || staging && _bundled.ShopContent.Contains(sku)) continue;
                    (missing ??= new List<string>()).Add(sku);
                }
                if (offSale != null)
                    foreach (string sku in offSale)
                        if (!_items.ContainsKey(sku)) (missing ??= new List<string>()).Add(sku);
                if (missing != null)
                {
                    if (staging && !allowDownload) await RequireInstalledAsync(Addressables.GetDownloadSizeAsync(missing));
                    await LoadBatchAsync(missing, allowDownload);
                }
                if (staging)
                {
                    _prepared = definition;
                    _offSale = offSale;
                }
                else _displayed = definition;
                ReleaseRetiredItems();
            }
            finally
            {
                _loading.Release();
            }
        }

        private void ReleaseRetiredItems()
        {
            List<string> retired = null;
            foreach (string sku in _items.Keys)
            {
                if (_prepared.ShopContent.Contains(sku) || _displayed?.ShopContent.Contains(sku) == true ||
                    _offSale?.Contains(sku) == true) continue;
                (retired ??= new List<string>()).Add(sku);
            }
            if (retired == null) return;
            foreach (string sku in retired)
            {
                _items.Remove(sku, out var item);
                Addressables.Release(item);
            }
        }

        private async Task LoadBatchAsync(List<string> addresses, bool allowDownload)
        {
            // Start together, but retain one reference per item. A group handle would pin every
            // unowned product in the same batch for as long as one retired skin remains owned.
            var loads = new AsyncOperationHandle<Item>[addresses.Count];
            try
            {
                for (int i = 0; i < loads.Length; i++)
                    loads[i] = Addressables.LoadAssetAsync<Item>(addresses[i]);
                for (int i = 0; i < loads.Length; i++)
                {
                    var item = await loads[i].Task;
                    if (!item || item.USku != addresses[i])
                        throw new InvalidOperationException("The assigned item is unavailable.", loads[i].OperationException);
                    if (item is Skin skin && !_bundled.ShopContent.Contains(item.USku))
                        await CheckVisualAsync(skin, allowDownload);
                }
                if (_disposed) throw new ObjectDisposedException(nameof(AddressableContent<TMap>));
                foreach (var load in loads) _items.Add(load.Result.USku, load.Result);
            }
            catch
            {
                foreach (var load in loads)
                    if (load.IsValid()) Addressables.Release(load);
                throw;
            }
        }

        private static async Task CheckVisualAsync(Skin skin, bool allowDownload)
        {
            if (skin.Visual == null || !skin.Visual.RuntimeKeyIsValid())
                throw new InvalidOperationException("The assigned skin needs a visual.");
            object key = skin.Visual.RuntimeKey;
            if (!allowDownload) await RequireInstalledAsync(Addressables.GetDownloadSizeAsync(key));
            var load = Addressables.LoadAssetAsync<GameObject>(key);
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
            foreach (var item in _items.Values) Addressables.Release(item);
            _items.Clear();
        }
    }
}
