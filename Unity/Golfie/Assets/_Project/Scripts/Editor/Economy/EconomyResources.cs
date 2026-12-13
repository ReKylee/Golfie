using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        public const string Root = "Assets/_Project/Cloud/Economy";
        private const string BootstrapPath = "Assets/_Project/Scenes/Bootstrap.unity";

        public static EconomyDefinition LoadDefinition() => Resolve(ReadAll());

        // Preview scenes let the designer inspect the saved defaults without switching scenes.
        public static EconomyDefinition ReadBundledDefinition()
        {
            var scene = EditorSceneManager.OpenPreviewScene(BootstrapPath);
            try
            {
                using var serialized = new SerializedObject(FindBootstrap(scene));
                return (EconomyDefinition)serialized.FindProperty("bundled").boxedValue;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        internal static EconomyDefinition RebuildDefaults()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before updating the bundled economy.");
            var entries = ReadAll();
            var definition = Resolve(entries, new PublicationContent());
            var scene = SceneManager.GetSceneByPath(BootstrapPath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(BootstrapPath, OpenSceneMode.Additive);
            else if (scene.isDirty)
                throw new InvalidOperationException("Save or discard your changes to Bootstrap before updating its bundled economy.");
            try
            {
                using var serialized = new SerializedObject(FindBootstrap(scene));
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
                var inventory = ValidateShop(definition);
                content?.Validate(definition, inventory);
            }
            return definition;

            object Read(string key, Type _)
            {
                string active = Domains.ActiveKey(key);
                return Domains.Read(active, (JObject)variant?[active] ?? entries[active].Value);
            }
        }

        internal static Dictionary<string, RemoteConfigSource> ReadAll()
        {
            var entries = new Dictionary<string, RemoteConfigSource>(StringComparer.Ordinal);
            foreach (string path in Directory.EnumerateFiles(Root, "*.rc", SearchOption.AllDirectories))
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
            Type type = Domains.TypeOf(key);
            string folder = type == typeof(CourseCatalogDefinition) ? "Courses/" :
                type == typeof(AbilityDefinition) ? "Abilities/" :
                type == typeof(ShopCatalogDefinition) ? "ShopCatalogs/" : "";
            return Root + "/" + folder + key + ".rc";
        }

        internal static RemoteConfigSource Require(IReadOnlyDictionary<string, RemoteConfigSource> entries, string key) =>
            entries.TryGetValue(key, out var entry) ? entry : throw new ArgumentException("Missing Remote Config resource: " + key);

        internal static string DomainKey(object draft) => draft switch
        {
            AbilityDefinition ability => "golfie_ability_" + ability.Id,
            ShopCatalogDefinition shop => "golfie_shop_" + shop.Id,
            CourseCatalogDefinition area => "golfie_courses_" + area.Id,
            _ => throw new InvalidOperationException("This domain can have only one active configuration.")
        };

        internal static RemoteConfigSource CreateDomain(object draft)
        {
            string key = DomainKey(draft);
            return new RemoteConfigSource(ResourcePath(key), Payload(draft, 1));
        }
    }
}
