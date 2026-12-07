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
        public void BundledDefinitionMatchesRemoteConfigAndNativeCourses()
        {
            var definition = LoadDefinition();
            Assert.That(_config.Definition, Is.Not.Null, "Rebuild the bundled defaults in the Economy Config window.");
            Assert.That(_config.Definition.Version, Is.EqualTo(definition.Version));
            Assert.That(_courses, Is.Not.Null);
            Assert.That(_courses.Count, Is.GreaterThan(0));
            var ids = new HashSet<int>();
            var addresses = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _courses.Count; i++)
            {
                var course = _courses[i];
                Assert.That(course, Is.Not.Null);
                Assert.That(course.Id, Is.GreaterThan(0));
                Assert.That(ids.Add(course.Id), Is.True, $"Duplicate course {course.Id}.");
                Assert.That(string.IsNullOrWhiteSpace(course.Address), Is.False, $"Course {course.Id}.");
                Assert.That(addresses.Add(course.Address), Is.True, $"Duplicate address {course.Address}.");
                Assert.That(_courses.Find(course.Id), Is.SameAs(course));
            }
            foreach (var course in definition.Courses)
                Assert.That(_courses.Find(course.Id), Is.Not.Null, $"Course {course.Id}");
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
                Assert.That(clone.FindCourse(expected.Courses[0].Id), Is.SameAs(clone.Definition.Courses[0]));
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
                Assert.That(copy.FindCourse(current.Courses[0].Id), Is.SameAs(current.Courses[0]));
                Assert.That(copy.FindCourse(previous.Courses[0].Id, previous.Version), Is.SameAs(previous.Courses[0]));
                Assert.That(copy.FindAbility(previous.Abilities[0].Id, previous.Version), Is.SameAs(previous.Abilities[0]));
                var item = current.Catalogs[0].Items[0];
                Assert.That(copy.FindItemDefinition(item.USku), Is.SameAs(item));
                Assert.That(copy.CatalogFor(oldOffer), Is.Null);
                Assert.That(_config.Definition.Version, Is.EqualTo(previous.Version));

                copy.SetDefinitions(current);
                Assert.That(copy.FindCourse(previous.Courses[0].Id, previous.Version), Is.Null);
                Assert.That(copy.FindAbility(previous.Abilities[0].Id, previous.Version), Is.Null);
            }
            finally { Object.DestroyImmediate(copy); }
        }

        [Test]
        public void CourseLookupUsesStableIdsAfterReorder()
        {
            var copy = Object.Instantiate(_courses);
            try
            {
                int originalId = copy[0].Id;
                string originalAddress = copy[0].Address;
                Assert.That(copy.Find(originalId), Is.SameAs(copy[0]));
                Assert.That(copy.IndexOf(originalId), Is.Zero);
                using var serialized = new SerializedObject(copy);
                serialized.FindProperty("entries").MoveArrayElement(0, 1);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(copy[1].Id, Is.EqualTo(originalId));
                Assert.That(copy.Find(originalId), Is.SameAs(copy[1]));
                Assert.That(copy.Find(originalId).Address, Is.EqualTo(originalAddress));
                Assert.That(copy.IndexOf(originalId), Is.EqualTo(1));
                Assert.That(copy.IndexOf(-1), Is.EqualTo(-1));
                Assert.That(copy.Find(-1), Is.Null);
            }
            finally { Object.DestroyImmediate(copy); }
        }

        [Test]
        public void CourseLookupRejectsAmbiguousIds()
        {
            var copy = Object.Instantiate(_courses);
            try
            {
                int duplicateId = copy[0].Id;
                using var serialized = new SerializedObject(copy);
                serialized.FindProperty("entries").GetArrayElementAtIndex(1)
                    .FindPropertyRelative("id").intValue = duplicateId;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                Assert.That(copy.IndexOf(duplicateId), Is.EqualTo(-1));
                Assert.That(copy.Find(duplicateId), Is.Null);
            }
            finally { Object.DestroyImmediate(copy); }
        }
    }
}
