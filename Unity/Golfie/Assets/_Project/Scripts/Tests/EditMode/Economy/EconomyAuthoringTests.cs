using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Editor.Economy;
using Golfie.Economy;
using Golfie.Save;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sirenix.OdinInspector.Editor;
using Unity.Services.RemoteConfig.Editor.Authoring.Core.Model;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using UnityEngine.TestTools;

namespace Golfie.Tests
{
    [Category("Integration")]
    public sealed class EconomyAuthoringTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            string name = "__EconomyAuthoringTests_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", name);
            _folder = "Assets/" + name;
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(_folder);

        [Test]
        public void NativeResourcesResolveTheirExactManifest()
        {
            var definition = EconomyResources.LoadDefinition();
            Assert.That(definition.Manifest.Version, Is.EqualTo(definition.Version));
            Assert.That(definition.Manifest.Resources().Count(), Is.EqualTo(5 + definition.Abilities.Length +
                definition.CourseCatalogs.Length + definition.Catalogs.Length));
            Assert.That(new EconomyIndex(definition).Offers.Count, Is.EqualTo(definition.Catalogs.Sum(catalog => catalog.Offers.Length)));
        }

        [TestCase(nameof(SaleDefinition.StartsAt))]
        [TestCase(nameof(SaleDefinition.DurationSeconds))]
        public void SaleSchemaPreservesExactIntegerBounds(string field)
        {
            var source = EconomyResources.ReadAll().Values.First(entry => EconomyResources.ValueType(entry.Key) == typeof(CatalogDefinition));
            var document = EconomyResources.Document(source);
            var window = document["entries"][source.Key][nameof(CatalogDefinition.Window)];
            window[field] = JToken.Parse("9223372036854775807");
            Assert.DoesNotThrow(() => EconomySchema.Validate(document, EconomyResources.SchemaPath, source.Key));

            window[field] = JToken.Parse("9223372036854775808");
            var error = Assert.Throws<ArgumentException>(() => EconomySchema.Validate(document, EconomyResources.SchemaPath, source.Key));
            Assert.That(error.Message, Does.Contain(field + " is outside its allowed range."));
        }

        [UnityTest]
        public IEnumerator StructuredWindowEditSavesOnlyTheSelectedResource()
        {
            var local = EconomyResources.ReadAll();
            var source = local.Values.First(entry => EconomyResources.ValueType(entry.Key) == typeof(AbilityDefinition));
            string originalText = File.ReadAllText(source.File.Path);
            var editable = AtPath(source, _folder + "/Ability.rc");
            yield return Complete(EconomyResources.WriteAsync(editable, EconomyResources.ReadValue(editable)));
            AssetDatabase.ImportAsset(editable.File.Path, ImportAssetOptions.ForceSynchronousImport);
            var window = ScriptableObject.CreateInstance<EconomyConfigWindow>();
            try
            {
                Field("_entries").SetValue(window, new Dictionary<string, RemoteConfigEntry> { [editable.Key] = editable });
                Invoke(window, "Select", editable.Key);
                var tree = (PropertyTree)Field("_tree").GetValue(window);
                tree.UpdateTree();
                var price = tree.GetPropertyAtPath("Value.CoinsPrice");
                Assert.That(price, Is.Not.Null, "The typed ability price must be editable in the Odin property tree.");
                int expected = ((AbilityDefinition)EconomyResources.ReadValue(editable)).CoinsPrice + 17;
                price.ValueEntry.WeakSmartValue = expected;
                tree.ApplyChanges();
                yield return Complete((Task)Invoke(window, "SaveResourceAsync", CancellationToken.None));
                Assert.That(((AbilityDefinition)EconomyResources.ReadValue(EconomyResources.ReadFile(editable.File.Path))).CoinsPrice, Is.EqualTo(expected));
                Assert.That(File.ReadAllText(source.File.Path), Is.EqualTo(originalText));
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [UnityTest]
        public IEnumerator CatalogDetailEditsWriteBackStructGrantsToOnlyThatCatalog()
        {
            var local = EconomyResources.ReadAll();
            var source = local.Values.First(entry => EconomyResources.ValueType(entry.Key) == typeof(CatalogDefinition));
            string originalText = File.ReadAllText(source.File.Path);
            var editable = AtPath(source, _folder + "/Catalog.rc");
            yield return Complete(EconomyResources.WriteAsync(editable, EconomyResources.ReadValue(editable)));
            AssetDatabase.ImportAsset(editable.File.Path, ImportAssetOptions.ForceSynchronousImport);
            Assert.That(AssetDatabase.LoadMainAssetAtPath(editable.File.Path), Is.Not.Null);
            string assetGuid = AssetDatabase.AssetPathToGUID(editable.File.Path);
            var window = ScriptableObject.CreateInstance<EconomyConfigWindow>();
            try
            {
                Field("_entries").SetValue(window, new Dictionary<string, RemoteConfigEntry> { [editable.Key] = editable });
                Invoke(window, "Select", editable.Key);
                var catalog = (CatalogDefinition)EconomyResources.ReadValue(editable);
                int itemIndex = Array.FindIndex(catalog.Items, item => item.Grants.Any(grant => grant.Key == SaveKeys.Coins.Name));
                int grantIndex = Array.FindIndex(catalog.Items[itemIndex].Grants, grant => grant.Key == SaveKeys.Coins.Name);
                int expected = catalog.Items[itemIndex].Grants[grantIndex].Amount + 17;
                var tree = (PropertyTree)Field("_tree").GetValue(window);
                tree.UpdateTree();
                var amount = tree.GetPropertyAtPath("Value.Items").Children[itemIndex]
                    .Children[nameof(ItemDefinition.Grants)].Children[grantIndex].Children[nameof(GrantDefinition.Amount)];
                Assert.That(amount, Is.Not.Null);
                amount.ValueEntry.WeakSmartValue = expected;
                tree.ApplyChanges();
                yield return Complete((Task)Invoke(window, "SaveResourceAsync", CancellationToken.None));
                var saved = (CatalogDefinition)EconomyResources.ReadValue(EconomyResources.ReadFile(editable.File.Path));
                Assert.That(saved.Items[itemIndex].Grants[grantIndex].Amount, Is.EqualTo(expected));
                AssetDatabase.ImportAsset(editable.File.Path, ImportAssetOptions.ForceSynchronousImport);
                Assert.That(AssetDatabase.LoadMainAssetAtPath(editable.File.Path), Is.Not.Null);
                amount.ValueEntry.WeakSmartValue = expected + 1;
                tree.ApplyChanges();
                yield return Complete((Task)Invoke(window, "SaveResourceAsync", CancellationToken.None));
                saved = (CatalogDefinition)EconomyResources.ReadValue(EconomyResources.ReadFile(editable.File.Path));
                Assert.That(saved.Items[itemIndex].Grants[grantIndex].Amount, Is.EqualTo(expected + 1));
                Assert.That(AssetDatabase.AssetPathToGUID(editable.File.Path), Is.EqualTo(assetGuid));
                Assert.That(File.ReadAllText(source.File.Path), Is.EqualTo(originalText));
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [UnityTest]
        public IEnumerator GrantChoicesUseNativeNamesAndPreserveUnresolvedKeys()
        {
            var source = EconomyResources.ReadAll().Values.First(entry => EconomyResources.ValueType(entry.Key) == typeof(CatalogDefinition));
            var editable = AtPath(source, _folder + "/Catalog.rc");
            yield return Complete(EconomyResources.WriteAsync(editable, EconomyResources.ReadValue(editable)));
            AssetDatabase.ImportAsset(editable.File.Path, ImportAssetOptions.ForceSynchronousImport);
            var window = ScriptableObject.CreateInstance<EconomyConfigWindow>();
            try
            {
                Field("_entries").SetValue(window, new Dictionary<string, RemoteConfigEntry> { [editable.Key] = editable });
                Invoke(window, "Select", editable.Key);
                var catalog = (CatalogDefinition)EconomyResources.ReadValue(editable);
                var choices = window.GrantTargets;
                Assert.That(choices.Keys.Take(2), Is.EqualTo(new[] { SaveKeys.Coins.Name, SaveKeys.Diamonds.Name }));
                Assert.That(choices.Labels.Take(2).Select(label => label.text), Is.EqualTo(new[] { "Coins", "Diamonds" }));
                string sku = catalog.Items.Select(item => item.USku)
                    .First(candidate => SaveKeys.ItemCount(candidate).Name != catalog.Items[0].Grants[0].Key);
                string target = SaveKeys.ItemCount(sku).Name;
                int choice = Array.IndexOf(choices.Keys, target);
                Assert.That(choice, Is.GreaterThanOrEqualTo(2));
                Assert.That(choices.Labels[choice].text, Is.EqualTo("Items/" + window.NativeItem(sku).DisplayName));
                Assert.That(window.PreviewFor(sku), Is.EqualTo(window.NativeItem(sku).Preview));

                var tree = (PropertyTree)Field("_tree").GetValue(window);
                tree.UpdateTree();
                var key = tree.GetPropertyAtPath("Value.Items").Children[0]
                    .Children[nameof(ItemDefinition.Grants)].Children[0].Children[nameof(GrantDefinition.Key)];
                Assert.That(key.GetAttribute<GrantReferenceAttribute>(), Is.Not.Null);
                key.ValueEntry.WeakSmartValue = choices.Keys[choice];
                tree.ApplyChanges();
                yield return Complete((Task)Invoke(window, "SaveResourceAsync", CancellationToken.None));
                var saved = (CatalogDefinition)EconomyResources.ReadValue(EconomyResources.ReadFile(editable.File.Path));
                Assert.That(saved.Items[0].Grants[0].Key, Is.EqualTo(target));

                string unresolved = SaveKeys.ItemCount("com.theclub.golfie.missing.catalog.product").Name;
                key.ValueEntry.WeakSmartValue = unresolved;
                tree.ApplyChanges();
                Invoke(window, "RefreshDesignPreview");
                Assert.That(window.GrantTargets.Keys, Does.Not.Contain(unresolved));
                Assert.That(key.ValueEntry.WeakSmartValue, Is.EqualTo(unresolved));
                yield return Complete((Task)Invoke(window, "SaveResourceAsync", CancellationToken.None));
                saved = (CatalogDefinition)EconomyResources.ReadValue(EconomyResources.ReadFile(editable.File.Path));
                Assert.That(saved.Items[0].Grants[0].Key, Is.EqualTo(unresolved));
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [Test]
        public void PublicationRequiresSkinVisualsWhileVirtualProductsNeedNoPrefab()
        {
            var definition = EconomyResources.LoadDefinition();
            var native = EconomyResources.NativeItems();
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            var item = native.Values.First(value => value is not Skin);
            Assert.That(EconomyResources.ContentIssue(item, settings), Is.Null);
            var skin = native.Values.OfType<Skin>().First(value => value.Visual != null && !string.IsNullOrEmpty(value.Visual.AssetGUID));
            bool wasDirty = EditorUtility.IsDirty(skin);
            var serialized = new SerializedObject(skin);
            var visual = serialized.FindProperty("visual.m_AssetGUID");
            string original = visual.stringValue;
            try
            {
                visual.stringValue = "";
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(EconomyResources.ContentIssue(skin, settings), Does.Contain("visual prefab"));
                var error = Assert.Throws<InvalidOperationException>(() => EconomyResources.ValidateContent(definition));
                Assert.That(error.Message, Does.Contain(skin.USku));
            }
            finally
            {
                serialized.Update();
                serialized.FindProperty("visual.m_AssetGUID").stringValue = original;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (!wasDirty) EditorUtility.ClearDirty(skin);
            }
        }

        [UnityTest]
        public IEnumerator AtomicSaveRetriesAfterAFileLockReleases()
        {
            var source = EconomyResources.ReadAll().Values.First(entry => EconomyResources.ValueType(entry.Key) == typeof(AbilityDefinition));
            var editable = AtPath(source, _folder + "/Ability.rc");
            yield return Complete(EconomyResources.WriteAsync(editable, EconomyResources.ReadValue(editable)));
            AssetDatabase.ImportAsset(editable.File.Path, ImportAssetOptions.ForceSynchronousImport);
            string original = File.ReadAllText(editable.File.Path);
            object previous = editable.Value;
            var changed = (AbilityDefinition)EconomyResources.ReadValue(editable);
            changed.CoinsPrice++;
            Task save;
            using (var held = File.Open(editable.File.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                save = EconomyResources.WriteAsync(editable, changed, original);
                double until = EditorApplication.timeSinceStartup + 0.15;
                while (EditorApplication.timeSinceStartup < until) yield return null;
                Assert.That(save.IsCompleted, Is.False, "The Editor can advance while the worker waits for file access.");
                Assert.That(editable.Value, Is.SameAs(previous));
                Assert.That(File.ReadAllText(editable.File.Path), Is.EqualTo(original));
            }
            yield return Complete(save);
            Assert.That(((AbilityDefinition)EconomyResources.ReadValue(editable)).CoinsPrice, Is.EqualTo(changed.CoinsPrice));
            Assert.That(((AbilityDefinition)EconomyResources.ReadValue(EconomyResources.ReadFile(editable.File.Path))).CoinsPrice,
                Is.EqualTo(changed.CoinsPrice));
            Assert.That(Directory.GetFiles(_folder, "*.tmp"), Is.Empty);
        }

        [UnityTest]
        public IEnumerator PersistentFileLockPreservesTheOriginalAndUnsavedWindow()
        {
            var source = EconomyResources.ReadAll().Values.First(entry => EconomyResources.ValueType(entry.Key) == typeof(AbilityDefinition));
            var editable = AtPath(source, _folder + "/Ability.rc");
            yield return Complete(EconomyResources.WriteAsync(editable, EconomyResources.ReadValue(editable)));
            AssetDatabase.ImportAsset(editable.File.Path, ImportAssetOptions.ForceSynchronousImport);
            string original = File.ReadAllText(editable.File.Path);
            object previous = editable.Value;
            var window = ScriptableObject.CreateInstance<EconomyConfigWindow>();
            try
            {
                Field("_entries").SetValue(window, new Dictionary<string, RemoteConfigEntry> { [editable.Key] = editable });
                Invoke(window, "Select", editable.Key);
                var draft = (EconomyConfigWindow.EditableValue)Field("_draft").GetValue(window);
                ((AbilityDefinition)draft.Value).CoinsPrice++;
                typeof(EditorWindow).GetProperty("hasUnsavedChanges")!.SetValue(window, true);
                using var held = File.Open(editable.File.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var save = (Task)Invoke(window, "SaveResourceAsync", CancellationToken.None);
                while (!save.IsCompleted) yield return null;
                Assert.Throws<IOException>(() => save.GetAwaiter().GetResult());
                Assert.Throws<IOException>(window.SaveChanges, "Native close must receive the failure instead of discarding the draft.");
                Assert.That(window.hasUnsavedChanges, Is.True);
                Assert.That(editable.Value, Is.SameAs(previous));
                Assert.That(File.ReadAllText(editable.File.Path), Is.EqualTo(original));
                Assert.That(Directory.GetFiles(_folder, "*.tmp"), Is.Empty);
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [UnityTest]
        public IEnumerator AtomicRetryRejectsAnExternalEdit()
        {
            var source = EconomyResources.ReadAll().Values.First(entry => EconomyResources.ValueType(entry.Key) == typeof(AbilityDefinition));
            var editable = AtPath(source, _folder + "/Ability.rc");
            yield return Complete(EconomyResources.WriteAsync(editable, EconomyResources.ReadValue(editable)));
            string original = File.ReadAllText(editable.File.Path);
            object previous = editable.Value;
            var changed = (AbilityDefinition)EconomyResources.ReadValue(editable);
            changed.CoinsPrice++;
            using var held = File.Open(editable.File.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Write);
            Task save = EconomyResources.WriteAsync(editable, changed, original);
            double until = EditorApplication.timeSinceStartup + 0.08;
            while (EditorApplication.timeSinceStartup < until) yield return null;
            Assert.That(save.IsCompleted, Is.False);
            File.AppendAllText(editable.File.Path, "\n");
            while (!save.IsCompleted) yield return null;
            Assert.Throws<InvalidOperationException>(() => save.GetAwaiter().GetResult());
            Assert.That(File.ReadAllText(editable.File.Path), Is.EqualTo(original + "\n"));
            Assert.That(editable.Value, Is.SameAs(previous));
            Assert.That(Directory.GetFiles(_folder, "*.tmp"), Is.Empty);
        }

        [UnityTest]
        public IEnumerator PublicationPlanIncludesOnlyTheNewDomainAndManifest()
        {
            var local = EconomyResources.ReadAll();
            var remote = Snapshot(local);
            var definition = EconomyResources.LoadDefinition();
            var abilitySource = local[definition.Manifest.Abilities[0]];
            var ability = EconomyResources.Fork(abilitySource, EconomyResources.ReadValue(abilitySource), local);
            ability.File.Path = _folder + "/AbilityV2.rc";
            var abilityValue = (AbilityDefinition)EconomyResources.ReadValue(ability);
            abilityValue.CoinsPrice++;
            yield return Complete(EconomyResources.WriteAsync(ability, abilityValue));
            local.Add(ability.Key, ability);

            var manifestSource = local[SaveKeys.ConfigVersion(definition.Version)];
            var manifest = EconomyResources.Fork(manifestSource, EconomyResources.ReadValue(manifestSource), local);
            manifest.File.Path = _folder + "/ManifestNext.rc";
            var manifestValue = (EconomyManifest)EconomyResources.ReadValue(manifest);
            manifestValue.Abilities[0] = ability.Key;
            yield return Complete(EconomyResources.WriteAsync(manifest, manifestValue));
            local.Add(manifest.Key, manifest);

            var plan = EconomyResources.PlanPublish(local, remote, manifestValue.Version);
            Assert.That(plan.DomainPaths, Is.EqualTo(new[] { ability.File.Path }));
            Assert.That(plan.ManifestPath, Is.EqualTo(manifest.File.Path));
            Assert.That(plan.SourceText.Keys, Does.Not.Contain(local[SaveKeys.ConfigKey].File.Path));
            Assert.That(plan.SourceText.Keys, Does.Not.Contain(local[EconomyResources.IntegrityKey].File.Path));
        }

        [Test]
        public void PublicationRejectsChangingAnExistingImmutableResource()
        {
            var local = EconomyResources.ReadAll();
            var remote = Snapshot(local);
            var definition = EconomyResources.LoadDefinition();
            string key = definition.Manifest.Abilities[0];
            remote[key]["CoinsPrice"] = remote[key].Value<int>("CoinsPrice") + 1;
            var error = Assert.Throws<InvalidOperationException>(() => EconomyResources.PlanPublish(local, remote, definition.Version));
            Assert.That(error.Message, Does.Contain(key));
            Assert.That(error.Message, Does.Contain("Fork"));
        }

        [UnityTest]
        public IEnumerator PullRefusesToOverwriteAFileChangedAfterItsPreview()
        {
            var local = EconomyResources.ReadAll();
            var remote = Snapshot(local);
            string key = EconomyResources.LoadDefinition().Manifest.Abilities[0];
            var changed = AtPath(local[key], _folder + "/Ability.rc");
            var value = (AbilityDefinition)EconomyResources.ReadValue(changed);
            value.CoinsPrice++;
            yield return Complete(EconomyResources.WriteAsync(changed, value));
            local[key] = changed;
            var plan = EconomyResources.PlanPull(local, remote);
            Assert.That(plan.Changes.Select(entry => entry.Key), Is.EqualTo(new[] { key }));
            File.AppendAllText(changed.File.Path, "\n");
            string externalEdit = File.ReadAllText(changed.File.Path);
            Task pull = EconomyResources.ApplyPullAsync(plan);
            while (!pull.IsCompleted) yield return null;
            Assert.Throws<InvalidOperationException>(() => pull.GetAwaiter().GetResult());
            Assert.That(File.ReadAllText(changed.File.Path), Is.EqualTo(externalEdit));
        }

        [Test]
        public void SchemaRejectsNegativePricesAndUnknownFields()
        {
            var entry = EconomyResources.ReadAll().Values.First(item => EconomyResources.ValueType(item.Key) == typeof(AbilityDefinition));
            var document = EconomyResources.Document(entry);
            document["entries"][entry.Key]["CoinsPrice"] = -1;
            Assert.Throws<ArgumentException>(() => EconomySchema.Validate(document, EconomyResources.SchemaPath, entry.Key));
            document["entries"][entry.Key]["CoinsPrice"] = 100;
            document["entries"][entry.Key]["CoinPrice"] = 100;
            Assert.Throws<ArgumentException>(() => EconomySchema.Validate(document, EconomyResources.SchemaPath, entry.Key));
        }

        [TestCase(typeof(EconomyManifest), "manifest")]
        [TestCase(typeof(ProgressionDefinition), "progression")]
        [TestCase(typeof(RankDefinition), "rank")]
        [TestCase(typeof(RgbaColor), "rgba")]
        [TestCase(typeof(WinDefinition), "wins")]
        [TestCase(typeof(RewardDefinition), "reward")]
        [TestCase(typeof(ClubDefinition), "club")]
        [TestCase(typeof(ClubTierDefinition), "club_tier")]
        [TestCase(typeof(ContinueDefinition), "continue")]
        [TestCase(typeof(AbilityDefinition), "ability")]
        [TestCase(typeof(CourseCatalogDefinition), "course_catalog")]
        [TestCase(typeof(CourseDefinition), "course")]
        [TestCase(typeof(ItemDefinition), "item")]
        [TestCase(typeof(GrantDefinition), "grant")]
        [TestCase(typeof(SaleDefinition), "sale")]
        [TestCase(typeof(CatalogDefinition), "catalog")]
        [TestCase(typeof(OfferDefinition), "offer")]
        public void SchemaCoversEveryCanonicalField(Type type, string name)
        {
            var schema = EconomyResources.ParseObject(File.ReadAllText(EconomyResources.SchemaPath));
            var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public).Select(field => field.Name);
            var properties = ((JObject)schema["$defs"][name]["properties"]).Properties().Select(property => property.Name);
            Assert.That(properties, Is.EquivalentTo(fields));
        }

        private static Dictionary<string, JToken> Snapshot(IReadOnlyDictionary<string, RemoteConfigEntry> entries) =>
            entries.ToDictionary(pair => pair.Key, pair => EconomyResources.Token(pair.Value.Value).DeepClone(), StringComparer.Ordinal);

        private static IEnumerator Complete(Task task)
        {
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        private static RemoteConfigEntry AtPath(RemoteConfigEntry source, string path)
        {
            var file = new RemoteConfigFile { Path = path, Entries = new List<RemoteConfigEntry>() };
            var entry = new RemoteConfigEntry { Key = source.Key, Value = EconomyResources.Token(source.Value).DeepClone(), File = file };
            file.Entries.Add(entry);
            return entry;
        }

        private static FieldInfo Field(string name) => typeof(EconomyConfigWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        private static object Invoke(EconomyConfigWindow window, string name, params object[] values) =>
            typeof(EconomyConfigWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, values);
    }
}
