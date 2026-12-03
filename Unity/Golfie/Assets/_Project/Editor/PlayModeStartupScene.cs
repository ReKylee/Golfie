using System.Linq;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Toolbars;
using UnityEngine;

namespace Golfie.Editor
{
    internal sealed class PlayModeStartupScene : AssetPostprocessor
    {
        private static readonly string Key = $"Golfie.StartupScene.{Application.dataPath}";

        private const string ToolbarPath = "Golfie/Startup Scene";

        [MainToolbarElement(ToolbarPath, defaultDockPosition = MainToolbarDockPosition.Middle, defaultDockIndex = 0)]
        private static MainToolbarElement Draw()
        {
            var scene = EditorSceneManager.playModeStartScene;
            var content = new MainToolbarContent(scene ? scene.name : "Open Scene", "Scene to start when you press Play");
            return new MainToolbarDropdown(content, ShowMenu)
            {
                enabled = !EditorApplication.isPlayingOrWillChangePlaymode
            };
        }

        [InitializeOnLoadMethod]
        private static void WatchPlayMode() =>
            EditorApplication.playModeStateChanged += _ => MainToolbar.Refresh(ToolbarPath);

        private static void ShowMenu(Rect rect)
        {
            var paths = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path).Prepend(string.Empty);
            var picker = new GenericSelector<string>("Startup Scene", false,
                path => path.Length == 0 ? "Open Scene" : System.IO.Path.ChangeExtension(path, null).Replace("/", " > "), paths);
            picker.EnableSingleClickToSelect();
            picker.SetSelection(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            picker.SelectionConfirmed += selection =>
            {
                string path = selection.Single();
                Select(path.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path));
            };
            picker.ShowInPopup(rect, 320);
        }

        private static void Select(SceneAsset scene)
        {
            if (scene)
                EditorPrefs.SetString(Key, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(scene)));
            else
                EditorPrefs.DeleteKey(Key);
            EditorSceneManager.playModeStartScene = scene;
            MainToolbar.Refresh(ToolbarPath);
        }

        // Wait for asset import before resolving the saved GUID. Leave existing overrides alone.
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved,
            string[] movedFrom, bool didDomainReload)
        {
            if (!didDomainReload || EditorSceneManager.playModeStartScene || !EditorPrefs.HasKey(Key))
                return;

            string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(Key));
            if (!string.IsNullOrEmpty(path))
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            MainToolbar.Refresh(ToolbarPath);
        }
    }
}
