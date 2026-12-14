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

        // Unity's start scene is a temporary override. Only the picker owns the saved choice.
        private static string SelectedPath => AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(Key));

        [MainToolbarElement(ToolbarPath, defaultDockPosition = MainToolbarDockPosition.Middle, defaultDockIndex = 0)]
        private static MainToolbarElement Draw()
        {
            string path = SelectedPath;
            string label = string.IsNullOrEmpty(path) ? "Open Scene" : System.IO.Path.GetFileNameWithoutExtension(path);
            var content = new MainToolbarContent(label, "Scene to start when you press Play");
            return new MainToolbarDropdown(content, ShowMenu)
            {
                enabled = !EditorApplication.isPlayingOrWillChangePlaymode
            };
        }

        [InitializeOnLoadMethod]
        private static void WatchPlayMode()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode) ApplySelection();
                else MainToolbar.Refresh(ToolbarPath);
            };
        }

        private static void ShowMenu(Rect rect)
        {
            var paths = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path).Prepend(string.Empty);
            var picker = new GenericSelector<string>("Startup Scene", false,
                path => path.Length == 0 ? "Open Scene" : System.IO.Path.ChangeExtension(path, null).Replace("/", " > "), paths);
            picker.EnableSingleClickToSelect();
            picker.SetSelection(SelectedPath);
            picker.SelectionConfirmed += selection =>
            {
                string path = selection.Single();
                if (path.Length == 0) EditorPrefs.DeleteKey(Key);
                else EditorPrefs.SetString(Key, AssetDatabase.AssetPathToGUID(path));
                ApplySelection();
            };
            picker.ShowInPopup(rect, 320);
        }

        private static void ApplySelection()
        {
            string path = SelectedPath;
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(path)
                ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            MainToolbar.Refresh(ToolbarPath);
        }

        // Resolve the GUID after import, without overriding a Play Mode transition in progress.
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved,
            string[] movedFrom, bool didDomainReload)
        {
            if (didDomainReload && !EditorApplication.isPlayingOrWillChangePlaymode) ApplySelection();
        }
    }
}
