using System;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace Golfie.Editor
{
    /// <summary>
    /// Play always starts from the first scene in the build list (Bootstrap), which creates the services,
    /// so pressing Play with the Game scene open works too. Bootstrap then loads the saved Game scene.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlayFromBootstrap
    {
        static PlayFromBootstrap()
        {
            EditorBuildSettingsScene first = Array.Find(EditorBuildSettings.scenes, scene => scene.enabled);
            EditorSceneManager.playModeStartScene = first == null ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(first.path);
        }
    }
}
