using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.DeploymentApi.Editor;
using UnityEditor.Purchasing.Editor.Authoring;
using UnityEditor.Purchasing.Editor.Authoring.Core;
using UnityEditor.Purchasing.Editor.Authoring.Core.Model;
using UnityEditor.Purchasing.Editor.Authoring.Core.Service;
using static Golfie.Editor.Economy.EconomyResources;

namespace Golfie.Editor.Economy
{
    /// <summary>
    /// Compares the listings used by the reviewed shops with Unity's default Remote Catalog.
    /// The native Deployment provider owns validation and writes.
    /// </summary>
    internal static class IapPublication
    {
        internal static async Task<List<string>> ChangesAsync(PublishPlan plan, Target target, CancellationToken token)
        {
            var changes = new List<string>();
            if (plan.Listings.Count == 0) return changes;

            target.Check();
            var client = PurchasingAuthoringServiceProvider.GetService<ILiveContentConfigClient>();
            await client.Initialize(target.EnvironmentId, target.Project, token);
            target.Check();
            var remote = await client.List(token);
            target.Check();
            var byId = new Dictionary<string, CatalogItem>(remote.Count, StringComparer.Ordinal);
            var products = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var listing in remote)
            {
                byId.Add(listing.CatalogListingId, listing);
                string product = listing.GetStoreIdOverride(StoreId.Google) ?? listing.uSku;
                if (!products.TryAdd(product, listing.CatalogListingId)) products[product] = null;
            }

            foreach (var (path, listing) in plan.Listings)
            {
                if (products.TryGetValue(listing.uSku, out string owner) && owner != listing.CatalogListingId)
                    throw new InvalidOperationException($"Another Remote Catalog listing uses Google product {listing.uSku}.");
                if (byId.TryGetValue(listing.CatalogListingId, out var existing))
                {
                    if (existing.uSku != listing.uSku || existing.ProductType != listing.ProductType)
                        throw new InvalidOperationException($"Use a new listing ID for {listing.uSku}. {listing.CatalogListingId} already has a different product or type.");
                    if (listing.ContentEquals(existing)) continue;
                }
                changes.Add(path);
            }
            return changes;
        }

        internal static async Task DeployAsync(PublishPlan plan, Target target, List<string> changes, CancellationToken token)
        {
            CheckSources(plan.SourceText);
            foreach (string path in changes)
                if (!plan.Listings[path].ContentEquals(ReadListing(path)))
                    throw new InvalidOperationException($"{path} changed. Compare again.");

            var deployment = Deployments.Instance.DeploymentWindow;
            var items = deployment.GetFromFiles(changes);
            if (items.Contains(null)) throw new InvalidOperationException("Import the changed .ucat files before deploying.");
            target.Check();
            await deployment.Deploy(items, token);
            target.Check();
            if ((await ChangesAsync(plan, target, token)).Count != 0)
                throw new InvalidOperationException("The Remote Catalog does not match yet. Check Services > Deployment, then compare again.");
        }
    }
}
