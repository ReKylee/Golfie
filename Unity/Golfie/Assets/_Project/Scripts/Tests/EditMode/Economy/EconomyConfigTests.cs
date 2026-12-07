using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Contracts;
using Golfie.Courses;
using Golfie.Editor.Economy;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public sealed class EconomyConfigTests
    {
        private EconomyConfig _config;
        private CourseCatalog _courses;

        [OneTimeSetUp]
        public void Load()
        {
            _config = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset");
            _courses = AssetDatabase.LoadAssetAtPath<CourseCatalog>("Assets/_Project/Data/Config/CourseCatalog.asset");
        }

        internal static EconomyDefinition LoadDefinition() => EconomyResources.LoadDefinition();

        [Test]
        public void AssignedItemsResolveUniqueAddressableAssetsBySku()
        {
            var assets = AssetDatabase.FindAssets("t:Item", new[] { "Assets/_Project/Data/Shop/Items" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<Item>)
                .ToDictionary(item => item.USku, StringComparer.Ordinal);
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            Assert.That(settings, Is.Not.Null);
            foreach (var item in new EconomyIndex(LoadDefinition()).Items.Values)
            {
                Assert.That(assets.TryGetValue(item.USku, out var asset), Is.True, item.USku);
                string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
                var entry = settings.FindAssetEntry(guid);
                Assert.That(entry, Is.Not.Null, item.USku);
                Assert.That(entry.address, Is.EqualTo(item.USku));
            }
        }

        [Test]
        public void BundledDefinitionSuppliesTheNativeAreaView()
        {
            var definition = LoadDefinition();
            Assert.That(_config.Definition, Is.Not.Null, "Rebuild the bundled defaults in the Economy Config window.");
            Assert.That(_config.Definition.Version, Is.EqualTo(definition.Version));
            Assert.That(_courses, Is.Not.Null);
            var area = definition.CourseCatalogs.Single(value => value.Id == _courses.Id);
            var view = Object.Instantiate(_courses);
            try
            {
                view.SetDefinition(area);
                Assert.That(view.Definition, Is.SameAs(area));
                Assert.That(view.Count, Is.EqualTo(area.Courses.Length));
                for (int i = 0; i < area.Courses.Length; i++)
                {
                    Assert.That(view[i], Is.SameAs(area.Courses[i]));
                    Assert.That(view.Find(area.Courses[i].Id), Is.SameAs(area.Courses[i]));
                }
                Assert.That(_courses.Definition, Is.Null, "The authored binding must not own another rule snapshot.");
            }
            finally { Object.DestroyImmediate(view); }
        }

        [Test]
        public void SerializedDefaultsSurviveAssetReloadAndInstantiation()
        {
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/GolfieEconomyCacheTest.asset");
            EconomyConfig clone = null;
            try
            {
                var expected = LoadDefinition();
                expected.Progression.InitialRequirement = 113;
                expected.DailyGifts[0] = new RewardDefinition { Coins = 731, Diamonds = 7 };
                var asset = Object.Instantiate(_config);
                asset.SetBundledDefinition(expected);
                AssetDatabase.CreateAsset(asset, path);
                AssetDatabase.SaveAssets();
                Resources.UnloadAsset(asset);
                var loaded = AssetDatabase.LoadAssetAtPath<EconomyConfig>(path);

                Assert.That(loaded.Definition, Is.Not.Null);
                Assert.That(loaded.Definition.Progression.InitialRequirement, Is.EqualTo(113));
                Assert.That(loaded.Definition.DailyGifts[0].Coins, Is.EqualTo(731));
                Assert.That(loaded.Definition.DailyGifts[0].Diamonds, Is.EqualTo(7));
                Assert.That(loaded.Definition.Club.Tiers, Is.EqualTo(expected.Club.Tiers));
                Assert.That(loaded.Definition.Progression.Ranks, Is.EqualTo(expected.Progression.Ranks));
                Assert.That(loaded.Definition.Catalogs[0].Items[0].Grants, Is.EqualTo(expected.Catalogs[0].Items[0].Grants));
                Assert.That(loaded.Definition.Manifest.Progression, Is.EqualTo(expected.Manifest.Progression));

                clone = Object.Instantiate(loaded);
                Assert.That(clone.Definition, Is.Not.SameAs(loaded.Definition));
                Assert.That(clone.Definition.DailyGifts, Is.Not.SameAs(loaded.Definition.DailyGifts));
                Assert.That(clone.FindCourse(expected.CourseCatalogs[0].Courses[0].Id), Is.SameAs(clone.Definition.CourseCatalogs[0].Courses[0]));
                clone.Definition.DailyGifts[0] = new RewardDefinition { Coins = 999 };
                Assert.That(loaded.Definition.DailyGifts[0].Coins, Is.EqualTo(731));
            }
            finally
            {
                if (clone) Object.DestroyImmediate(clone);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void AssignedAndRetainedIndexesReferenceExistingSnapshotsAndExpireTogether()
        {
            var copy = Object.Instantiate(_config);
            try
            {
                var previous = LoadDefinition();
                var current = LoadDefinition();
                current.Manifest.Version = ++current.Version;
                current.Abilities[0].CoinsPrice++;
                copy.SetDefinitions(previous);
                var oldOffer = previous.Catalogs[0].Offers[0];
                Assert.That(copy.CatalogFor(oldOffer), Is.SameAs(previous.Catalogs[0]));

                copy.SetDefinitions(current, new[] { previous });
                Assert.That(copy.Definition, Is.SameAs(current));
                Assert.That(copy.FindCourse(current.CourseCatalogs[0].Courses[0].Id), Is.SameAs(current.CourseCatalogs[0].Courses[0]));
                Assert.That(copy.FindCourse(previous.CourseCatalogs[0].Courses[0].Id, previous.Version), Is.SameAs(previous.CourseCatalogs[0].Courses[0]));
                Assert.That(copy.FindAbility(previous.Abilities[0].Id, previous.Version), Is.SameAs(previous.Abilities[0]));
                var item = current.Catalogs[0].Items[0];
                Assert.That(copy.FindItemDefinition(item.USku), Is.SameAs(item));
                Assert.That(copy.CatalogFor(oldOffer), Is.Null);
                Assert.That(_config.Definition.Version, Is.EqualTo(previous.Version));

                copy.SetDefinitions(current);
                Assert.That(copy.FindCourse(previous.CourseCatalogs[0].Courses[0].Id, previous.Version), Is.Null);
                Assert.That(copy.FindAbility(previous.Abilities[0].Id, previous.Version), Is.Null);
            }
            finally { Object.DestroyImmediate(copy); }
        }

        [Test]
        public void CourseLookupUsesTheNewAssignmentOrder()
        {
            var copy = Object.Instantiate(_courses);
            try
            {
                var area = new CourseCatalogDefinition
                {
                    Id = copy.Id,
                    Courses = new[] { new CourseDefinition { Id = "forest_01" }, new CourseDefinition { Id = "forest_02" } }
                };
                copy.SetDefinition(area);
                var first = copy[0];
                Assert.That(copy.IndexOf(first.Id), Is.Zero);
                var reordered = new CourseCatalogDefinition
                {
                    Id = area.Id, Courses = area.Courses.Reverse().ToArray()
                };
                copy.SetDefinition(reordered);

                Assert.That(copy.Definition, Is.SameAs(reordered));
                Assert.That(copy.Find(first.Id), Is.SameAs(first));
                Assert.That(copy.IndexOf(first.Id), Is.EqualTo(reordered.Courses.Length - 1));
                Assert.That(copy.IndexOf("missing"), Is.EqualTo(-1));
                Assert.That(copy.Find("missing"), Is.Null);
                Assert.That(copy.Find("FOREST_01"), Is.Null);
                Assert.That(copy.Find(null), Is.Null);
                Assert.That(area.Courses[0], Is.SameAs(first));
            }
            finally { Object.DestroyImmediate(copy); }
        }

        [Test]
        public void MissingAreaClearsOnlyThatPlayersView()
        {
            var first = Object.Instantiate(_courses);
            var second = Object.Instantiate(_courses);
            try
            {
                var area = LoadDefinition().CourseCatalogs.Single(value => value.Id == first.Id);
                first.SetDefinition(area);
                second.SetDefinition(area);
                string id = area.Courses[0].Id;
                first.SetDefinition(null);

                Assert.That(first.Definition, Is.Null);
                Assert.That(first.Count, Is.Zero);
                Assert.That(first.Find(id), Is.Null);
                Assert.That(first.IndexOf(id), Is.EqualTo(-1));
                Assert.That(second.Find(id), Is.SameAs(area.Courses[0]));
                Assert.That(_courses.Definition, Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }
    }
}
