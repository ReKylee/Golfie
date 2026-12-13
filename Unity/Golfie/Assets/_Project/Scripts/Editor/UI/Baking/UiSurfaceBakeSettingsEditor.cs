using System;
using UnityEditor;
using UnityEngine;

namespace Golfie.UI.Editor
{
    [CustomEditor(typeof(UiSurfaceBakeSettings))]
    internal sealed class UiSurfaceBakeSettingsEditor : UnityEditor.Editor
    {
        private string _error;

        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox("Player builds bake these sources and update their atlases before Addressables builds content. Bake here to preview changes.", MessageType.Info);
            DrawDefaultInspector();
            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Bake and Update Atlases", GUILayout.Height(30)))
                {
                    try
                    {
                        UiTextureBaker.Bake(EditorUserBuildSettings.activeBuildTarget, (UiSurfaceBakeSettings)target);
                        _error = null;
                    }
                    catch (Exception exception) { _error = exception.Message; }
                }
            }
            if (!string.IsNullOrEmpty(_error)) EditorGUILayout.HelpBox(_error, MessageType.Error);
        }
    }
}
