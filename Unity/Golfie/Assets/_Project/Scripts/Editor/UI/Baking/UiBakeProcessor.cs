using System;
using UnityEditor;
using UnityEditor.Build;

namespace Golfie.UI.Editor
{
    internal sealed class UiBakeProcessor : BuildPlayerProcessor
    {
        // Addressables builds content at order 1.
        public override int callbackOrder => 0;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            var guids = AssetDatabase.FindAssets("t:UiSurfaceBakeSettings");
            var settings = new UiSurfaceBakeSettings[guids.Length];
            for (var i = 0; i < guids.Length; i++)
                settings[i] = AssetDatabase.LoadAssetAtPath<UiSurfaceBakeSettings>(AssetDatabase.GUIDToAssetPath(guids[i]));
            try { UiTextureBaker.Bake(context.BuildPlayerOptions.target, settings); }
            catch (Exception error) { throw new BuildFailedException("UI baking failed: " + error.Message); }
        }
    }
}
