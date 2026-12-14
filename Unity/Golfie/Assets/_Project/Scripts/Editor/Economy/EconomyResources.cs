using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Golfie.Courses;
using Golfie.Services;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Domains = Golfie.Contracts.EconomyResources;
using Golfie.Contracts;
using Newtonsoft.Json.Linq;

namespace Golfie.Editor.Economy
{
    public static partial class EconomyResources
    {
        private const string DataFolder = "Assets/_Project/Data";
        private const string RemoteConfigFolder = DataFolder + "/RemoteConfig";
        private const string ItemFolder = DataFolder + "/Items";
        private const string ListingFolder = DataFolder + "/IAP";
        internal const string EventFolder = DataFolder + "/Events";
        internal const string LeaderboardFolder = "Assets/_Project/Cloud/Leaderboards";
        private const string BootstrapPath = "Assets/_Project/Scenes/Bootstrap.unity";

        public static EconomyDefinition LoadDefinition() => Resolve(ReadAll());

        internal static void ValidateLocal() => Resolve(ReadAll(), new PublicationContent());

        // Preview scenes let the designer inspect the saved defaults without switching scenes.
        internal static EconomyDefinition ReadBundledDefinition(bool verifyContent = false)
        {
            var scene = EditorSceneManager.OpenPreviewScene(BootstrapPath);
            try
            {
                using var serialized = new SerializedObject(FindBootstrap(scene));
                var definition = (EconomyDefinition)serialized.FindProperty("bundled").boxedValue;
                if (verifyContent)
                {
                    var content = new PublicationContent(localOnly: true);
                    RequireHomeMap(definition, content);
                    content.Validate(definition);
                }
                return definition;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static void RequireHomeMap(EconomyDefinition definition, PublicationContent content)
        {
            if (definition?.CourseCatalogs is not { Length: > 0 } ||
                CourseNavigation.BundledHome(definition).MapPrefabAddress != content.EmbeddedAddress)
                throw new InvalidOperationException("The first bundled course catalog in Remote Config key order must use the default map placed in Game.");
        }

        internal static EconomyDefinition RebuildDefaults()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before updating the bundled economy.");
            var entries = ReadAll();
            var content = new PublicationContent(localOnly: true);
            var definition = Resolve(entries, content);
            var scene = SceneManager.GetSceneByPath(BootstrapPath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Additive);
            else if (scene.isDirty)
                throw new InvalidOperationException("Save or discard your changes to Bootstrap before updating its bundled economy.");
            try
            {
                using var serialized = new SerializedObject(FindBootstrap(scene));
                RequireHomeMap(definition, content);
                serialized.FindProperty("bundled").boxedValue = definition;
                serialized.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Unity could not save the Bootstrap scene.");
                return definition;
            }
            finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
        }

        private static Bootstrap FindBootstrap(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.TryGetComponent(out Bootstrap bootstrap)) return bootstrap;
            throw new InvalidOperationException("The Bootstrap scene is missing its startup component.");
        }

        private static EconomyDefinition Resolve(IReadOnlyDictionary<string, RemoteConfigSource> entries,
            PublicationContent content = null, EconomyDefinition baseline = null, JObject variant = null)
        {
            var keys = entries.Values.Select(entry => Domains.Key(entry.Key, variant?[entry.Key]?.Value<int>("Version") ?? entry.Version))
                .OrderBy(key => key, StringComparer.Ordinal);
            var definition = Domains.Resolve(string.Join(",", keys), Read, baseline);

            if (definition.Progression != baseline?.Progression) ValidateProgression(definition.Progression);
            if (definition.Club != baseline?.Club) ValidateClub(definition.Club);
            ValidateAbilities(definition);
            bool coursesChanged = definition.CourseCatalogs != baseline?.CourseCatalogs;
            if (coursesChanged || definition.Wins.StickerSlots != baseline?.Wins.StickerSlots)
                ValidateCourses(definition);
            // First-win sales reference courses, so a course change also affects shop validity.
            if (coursesChanged || definition.ShopCatalogs != baseline?.ShopCatalogs)
            {
                ValidateShop(definition, content);
                content?.Validate(definition);
            }
            return definition;

            object Read(string key, Type _)
            {
                string active = Domains.ActiveKey(key);
                return Domains.Read(active, (JObject)variant?[active] ?? entries[active].Value);
            }
        }

        internal static IEnumerable<string> RemoteConfigFiles() =>
            Directory.EnumerateFiles(RemoteConfigFolder, "*.rc", SearchOption.AllDirectories);

        internal static Dictionary<string, RemoteConfigSource> ReadAll()
        {
            var entries = new Dictionary<string, RemoteConfigSource>(StringComparer.Ordinal);
            foreach (string path in RemoteConfigFiles())
            {
                var entry = ReadFile(path.Replace('\\', '/'));
                string expected = ResourcePath(entry.Key);
                if (entry.Path != expected)
                    throw new ArgumentException($"{path}: the only file for {entry.Key} must be {expected}.");
                entries.Add(entry.Key, entry);
            }
            return entries;
        }

        private static string ResourcePath(string key)
        {
            if (!Domains.IsActive(key)) throw new ArgumentException("Expected an active Remote Config key: " + key);
            return RemoteConfigFolder + "/" + key + ".rc";
        }

        internal static RemoteConfigSource Require(IReadOnlyDictionary<string, RemoteConfigSource> entries, string key) =>
            entries.TryGetValue(key, out var entry) ? entry : throw new ArgumentException("Missing Remote Config resource: " + key);

        internal static RemoteConfigSource CreateDomain(object draft)
        {
            var value = Payload(draft, 1);
            string key = AuthoringDomain.For(draft.GetType()).Key(value);
            return new RemoteConfigSource(ResourcePath(key), value);
        }
    }
}
