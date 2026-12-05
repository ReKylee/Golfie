namespace Golfie.Economy;

/// <summary>
/// Built once from approved server releases. A store SKU keeps its original grant
/// and ledger version even when its listing leaves the active shop.
/// </summary>
public sealed class IapPayouts
{
    private readonly Dictionary<string, (ShopItem Item, int Version)> _listings = new(StringComparer.Ordinal);

    public IapPayouts(params Economy[] releases)
    {
        var grants = new Dictionary<string, (ShopItem Item, int Version)>(StringComparer.Ordinal);
        foreach (var release in releases.OrderBy(r => r.Version))
        {
            foreach (var offer in release.Shop.Offers.OfType<IapOffer>())
            {
                var item = offer.Item;
                if (!grants.TryGetValue(item.USku, out var original))
                    grants.Add(item.USku, original = (item, release.Version));
                else if (original.Item.GetType() != item.GetType() ||
                    !original.Item.Grants.ToHashSet().SetEquals(item.Grants))
                    throw new InvalidDataException($"Use a new uSKU to change the payout of '{offer.USku}'.");

                if (!_listings.TryAdd(offer.CatalogListingId, original) &&
                    _listings[offer.CatalogListingId].Item.USku != item.USku)
                    throw new InvalidDataException($"Listing '{offer.CatalogListingId}' already identifies a different item.");
            }
        }
    }

    internal bool TryGet(string catalogListingId, string uSku, out (ShopItem Item, int Version) terms) =>
        _listings.TryGetValue(catalogListingId, out terms) && terms.Item.USku == uSku;
}
