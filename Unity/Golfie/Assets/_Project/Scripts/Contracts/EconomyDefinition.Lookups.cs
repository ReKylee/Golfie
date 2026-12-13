using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Save;
using Newtonsoft.Json;

namespace Golfie.Contracts
{
    public sealed partial class EconomyDefinition
    {
        [NonSerialized] private string _rewardVersion;
        [JsonIgnore] public string RewardVersion => _rewardVersion ??= EconomyResources.RewardVersion(Version);

        [NonSerialized] private IReadOnlyDictionary<string, CourseCatalogDefinition> _areas;
        [NonSerialized] private IReadOnlyDictionary<string, CourseDefinition> _courses;
        [NonSerialized] private IReadOnlyDictionary<string, AbilityDefinition> _abilities;
        [NonSerialized] private IReadOnlyDictionary<string, ItemDefinition> _items;
        [NonSerialized] private HashSet<string> _shopContent;
        [NonSerialized] private IReadOnlyDictionary<string, (OfferDefinition Offer, ShopCatalogDefinition Catalog)> _offers;

        [JsonIgnore] public IReadOnlyDictionary<string, CourseCatalogDefinition> Areas =>
            _areas ??= CourseCatalogs.ToDictionary(area => area.Id, StringComparer.Ordinal);

        [JsonIgnore] public IReadOnlyDictionary<string, CourseDefinition> Courses =>
            _courses ??= CoursesById();

        [JsonIgnore] public IReadOnlyDictionary<string, AbilityDefinition> AbilityRules =>
            _abilities ??= Abilities.ToDictionary(ability => ability.Id, StringComparer.Ordinal);

        [JsonIgnore] public IReadOnlyDictionary<string, ItemDefinition> Items =>
            _items ??= ItemsBySku();

        [JsonIgnore] public IReadOnlyDictionary<string, (OfferDefinition Offer, ShopCatalogDefinition Catalog)> Offers =>
            _offers ??= OffersByListing();

        /// <summary>
        /// Native presentations needed for listings and their displayed inventory grants.
        /// </summary>
        [JsonIgnore] public IReadOnlyCollection<string> ShopContent => _shopContent ??= RequiredItems();

        private HashSet<string> RequiredItems()
        {
            var addresses = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (offer, _) in Offers.Values)
            {
                addresses.Add(offer.USku);
                foreach (var grant in Items[offer.USku].Grants)
                    if (SaveKeys.ItemSku(grant.Key) is { } sku) addresses.Add(sku);
            }
            return addresses;
        }

        private Dictionary<string, CourseDefinition> CoursesById()
        {
            var courses = new Dictionary<string, CourseDefinition>(StringComparer.Ordinal);
            foreach (var area in CourseCatalogs)
                foreach (var course in area.Courses)
                {
                    course.AreaId = area.Id;
                    courses.Add(course.Id, course);
                }
            return courses;
        }

        private Dictionary<string, ItemDefinition> ItemsBySku()
        {
            var items = new Dictionary<string, ItemDefinition>(StringComparer.Ordinal);
            foreach (var shop in ShopCatalogs)
                foreach (var item in shop.Items)
                {
                    item.ShopId = shop.Id;
                    items.Add(item.USku, item);
                }
            return items;
        }

        private Dictionary<string, (OfferDefinition, ShopCatalogDefinition)> OffersByListing()
        {
            var offers = new Dictionary<string, (OfferDefinition, ShopCatalogDefinition)>(StringComparer.Ordinal);
            foreach (var shop in ShopCatalogs)
                foreach (var offer in shop.Offers)
                    offers.Add(offer.CatalogListingId, (offer, shop));
            return offers;
        }

        internal void ReuseLookups(EconomyDefinition previous)
        {
            if (ReferenceEquals(CourseCatalogs, previous.CourseCatalogs))
            {
                _areas = previous._areas;
                _courses = previous._courses;
            }
            if (ReferenceEquals(ShopCatalogs, previous.ShopCatalogs))
            {
                _items = previous._items;
                _shopContent = previous._shopContent;
                _offers = previous._offers;
            }
            if (ReferenceEquals(Abilities, previous.Abilities)) _abilities = previous._abilities;
        }
    }
}
