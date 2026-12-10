#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed partial class EconomyManifestTests
    {
        [Test]
        public void ChangingOneDomainPinsANewCombinationWithoutCopyingUnchangedDefinitions()
        {
            var (manifest, values) = Resources();
            var first = manifest.Compose(values);
            var alternative = new WinDefinition
            {
                XpCompletion = 400, CoinsByStars = new[] { 10, 20, 30 }, StickerSlots = 10, StickersPerPage = 2
            };
            values.Add("golfie_wins_v2", alternative);
            var next = Manifest();
            next.Version = 2;
            next.Wins = "golfie_wins_v2";
            var second = next.Compose(values);

            Assert.That(second.Version, Is.EqualTo(2));
            Assert.That(second.Manifest, Is.SameAs(next));
            Assert.That(second.Wins, Is.SameAs(alternative));
            Assert.That(first.Wins, Is.Not.SameAs(alternative));
            Assert.That(second.Progression, Is.SameAs(first.Progression));
            Assert.That(second.Catalogs[0].Items[0], Is.SameAs(first.Catalogs[0].Items[0]));
            Assert.That(second.Catalogs[0], Is.SameAs(first.Catalogs[0]));
            Assert.That(new EconomyIndex(second).Offers["green_skin"], Is.SameAs(second.Catalogs[0].Offers[0]));
        }

        [Test]
        public void MissingOrIncorrectlyTypedPartsCannotBecomeAnAssignedSnapshot()
        {
            var (manifest, values) = Resources();
            values.Remove(manifest.Club);
            Assert.That(() => manifest.Compose(values), Throws.TypeOf<ArgumentException>());
            values[manifest.Club] = new WinDefinition();
            Assert.That(() => manifest.Compose(values), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void MutableOrCrossDomainReferencesAreRejected()
        {
            var manifest = Manifest();
            manifest.Wins = "golfie_wins";
            Assert.That(() => manifest.Resources().ToArray(), Throws.TypeOf<ArgumentException>());
            manifest.Wins = manifest.Club;
            Assert.That(() => manifest.Resources().ToArray(), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void DuplicateOrExcessiveReferencesAreRejectedBeforeComposition()
        {
            var manifest = Manifest();
            manifest.Catalogs = new[] { "golfie_catalog_core_v1", "golfie_catalog_core_v1" };
            Assert.That(() => manifest.Resources().ToArray(), Throws.TypeOf<ArgumentException>());
            manifest.Catalogs = new string[EconomyManifest.MaximumResources];
            Assert.That(() => manifest.Resources().ToArray(), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void ListingIdentityIsUniqueAcrossCatalogs()
        {
            var definition = EconomyRulesTests.Definition();
            definition.Catalogs = new[] { definition.Catalogs[0], new CatalogDefinition
            {
                Id = "event", Offers = new[] { definition.Catalogs[0].Offers[0] }
            } };
            Assert.That(() => new EconomyIndex(definition), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void EventOffersCanReferenceCoreItemsWithoutRedefiningThem()
        {
            var definition = EconomyRulesTests.Definition();
            var core = definition.Catalogs[0];
            var offer = new OfferDefinition
            {
                CatalogListingId = "winter_green", USku = core.Items[0].USku,
                Kind = PurchaseKind.Wallet, CoinsPrice = 1
            };
            definition.Catalogs = new[] { core, new CatalogDefinition { Id = "winter", Offers = new[] { offer } } };
            var index = new EconomyIndex(definition);
            Assert.That(index.Items, Has.Count.EqualTo(1));
            Assert.That(index.Items[offer.USku], Is.SameAs(core.Items[0]));
            Assert.That(index.CatalogFor[offer.CatalogListingId].Id, Is.EqualTo("winter"));
        }

        [Test]
        public void DifferentCatalogsCannotRedefineTheSameItem()
        {
            var definition = EconomyRulesTests.Definition();
            var core = definition.Catalogs[0];
            definition.Catalogs = new[] { core, new CatalogDefinition { Id = "winter", Items = core.Items } };
            Assert.That(() => new EconomyIndex(definition), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void InventoryGrantsCannotReferenceAnItemMissingFromEveryCatalog()
        {
            var definition = EconomyRulesTests.Definition();
            definition.Catalogs[0].Items[0].Grants = new[] {
                new GrantDefinition { Key = SaveKeys.ItemCount("com.theclub.golfie.removed").Name, Amount = 1, Limit = 1 } };
            Assert.That(() => new EconomyIndex(definition), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void BundleGrantsCanReferenceAnItemInALaterCatalog()
        {
            var definition = EconomyRulesTests.Definition();
            const string sku = "com.theclub.golfie.winter";
            var grant = new GrantDefinition { Key = SaveKeys.ItemCount(sku).Name, Amount = 1, Limit = 1 };
            definition.Catalogs[0].Items[0].Grants = new[] { grant };
            var target = new ItemDefinition { USku = sku, Grants = new[] { grant } };
            definition.Catalogs = new[] { definition.Catalogs[0],
                new CatalogDefinition { Id = "winter", Items = new[] { target } } };
            Assert.That(new EconomyIndex(definition).Items[sku], Is.SameAs(target));
        }

        [Test]
        public void ClosingACatalogRetainsOwnedItemDefinitionsAndClosesItsOffers()
        {
            var definition = EconomyRulesTests.Definition();
            var catalog = definition.Catalogs[0];
            catalog.Window.Kind = SaleKind.Closed;
            var rules = new EconomyRules(definition);
            Assert.That(rules.Item(catalog.Items[0].USku), Is.SameAs(catalog.Items[0]));
            Assert.That(rules.SaleOpen(catalog.Offers[0], new PlayerData(), 1_800_000_000), Is.False);
        }

        [Test]
        public void CourseCatalogsShareTheirAuthoredObjectsAndSupportCrossAreaPrerequisites()
        {
            var (manifest, values) = Resources();
            var core = (CourseCatalogDefinition)values[manifest.CourseCatalogs[0]];
            var winter = new CourseCatalogDefinition
            {
                Id = "winter", Courses = new[] { new CourseDefinition
                    { Id = "2", PreviousId = "1", MoveLimit = 6, TwoStarMoves = 1, ThreeStarMoves = 3 } }
            };
            manifest.CourseCatalogs = new[] { manifest.CourseCatalogs[0], "golfie_courses_winter_v1" };
            values.Add(manifest.CourseCatalogs[1], winter);

            var definition = manifest.Compose(values);
            var index = new EconomyIndex(definition);
            Assert.That(definition.CourseCatalogs[0], Is.SameAs(core));
            Assert.That(definition.CourseCatalogs[1], Is.SameAs(winter));
            Assert.That(index.CourseCatalogs["winter"], Is.SameAs(winter));
            Assert.That(index.Courses["1"], Is.SameAs(core.Courses[0]));
            Assert.That(index.Courses["2"], Is.SameAs(winter.Courses[0]));
            Assert.That(index.Courses["2"].PreviousId, Is.EqualTo("1"));
        }

        [Test]
        public void CourseIdsMustBeUniqueAcrossEveryCatalog()
        {
            var definition = EconomyRulesTests.Definition();
            var core = definition.CourseCatalogs[0];
            definition.CourseCatalogs = new[] { core,
                new CourseCatalogDefinition { Id = "winter", Courses = core.Courses } };
            Assert.That(() => new EconomyIndex(definition), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void CourseCatalogIdentityMustBeUnique()
        {
            var definition = EconomyRulesTests.Definition();
            definition.CourseCatalogs = new[] { definition.CourseCatalogs[0],
                new CourseCatalogDefinition { Id = "core" } };
            Assert.That(() => new EconomyIndex(definition), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void MissingCrossAreaPrerequisiteIsRejected()
        {
            var definition = EconomyRulesTests.Definition();
            definition.CourseCatalogs[0].Courses[0].PreviousId = "2";
            Assert.That(() => new EconomyIndex(definition), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void CyclicPrerequisitesAcrossCourseCatalogsAreRejected()
        {
            var definition = EconomyRulesTests.Definition();
            var core = definition.CourseCatalogs[0];
            core.Courses[0].PreviousId = "2";
            definition.CourseCatalogs = new[] { core, new CourseCatalogDefinition
            {
                Id = "winter", Courses = new[] { new CourseDefinition
                    { Id = "2", PreviousId = "1", MoveLimit = 6, TwoStarMoves = 1, ThreeStarMoves = 3 } }
            } };
            Assert.That(() => new EconomyIndex(definition), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void CheckedInNativeResourcesComposeWithNoMissingOrOrphanedDomains()
        {
            var (definition, keys, manifests) = ReadNativeDefinition();
            var index = new EconomyIndex(definition);
            Assert.That(definition.Manifest, Is.Not.Null);
            var manifestKeys = manifests.Select(manifest => SaveKeys.ConfigVersion(manifest.Version))
                .ToHashSet(StringComparer.Ordinal);
            Assert.That(manifests.SelectMany(manifest => manifest.Resources()).Select(resource => resource.Key).Distinct(),
                Is.EquivalentTo(keys.Where(key => key != "golfie_economy" && key != "golfie_require_integrity" &&
                    !manifestKeys.Contains(key))));
            Assert.That(index.Abilities.Values.Select(ability => ability.Effect),
                Is.EquivalentTo(new[] { AbilityEffect.Undo, AbilityEffect.Magnet }));
            Assert.That(index.CatalogFor.Count, Is.EqualTo(index.Offers.Count));
        }

        internal static (EconomyManifest Manifest, Dictionary<string, object> Values) Resources()
        {
            var definition = EconomyRulesTests.Definition();
            var manifest = Manifest();
            return (manifest, new Dictionary<string, object>
            {
                [manifest.Progression] = definition.Progression,
                [manifest.Wins] = definition.Wins,
                [manifest.DailyGifts] = definition.DailyGifts,
                [manifest.Club] = definition.Club,
                [manifest.Continue] = definition.Continue,
                [manifest.Abilities[0]] = definition.Abilities[0],
                [manifest.Abilities[1]] = definition.Abilities[1],
                [manifest.CourseCatalogs[0]] = definition.CourseCatalogs[0],
                [manifest.Catalogs[0]] = definition.Catalogs[0]
            });
        }

        private static EconomyManifest Manifest() => new()
        {
            Version = 1, Progression = "golfie_progression_v1", Wins = "golfie_wins_v1",
            DailyGifts = "golfie_daily_gifts_v1", Club = "golfie_club_v1", Continue = "golfie_continue_v1",
            Abilities = new[] { "golfie_ability_undo_v1", "golfie_ability_magnet_v1" },
            CourseCatalogs = new[] { "golfie_courses_core_v1" },
            Catalogs = new[] { "golfie_catalog_core_v1" }
        };
    }
}
