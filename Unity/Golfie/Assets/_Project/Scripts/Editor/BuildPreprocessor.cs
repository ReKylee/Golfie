using System;
using Golfie.Services;
using Golfie.UI.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Golfie.Editor
{
    internal sealed class BuildPreprocessor : BuildPlayerProcessor, IProcessSceneWithReport
    {
        private const string ProductionId = "ec4c7b1e-cd6c-4c48-8c53-0f1309bfa6af";

        // Addressables 5 builds player content in PrepareForBuild at order 1.
        public override int callbackOrder => 0;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            var options = context.BuildPlayerOptions;
            if (options.target == BuildTarget.Android &&
                (options.options & BuildOptions.Development) == 0 &&
                (PlayerSettings.GetManagedCodeVariant(NamedBuildTarget.Android) != ManagedCodeVariant.Release ||
                 (options.options & BuildOptions.AllowDebugging) != 0))
                throw new BuildFailedException("Android release builds require the Release managed code variant.");

            var guids = AssetDatabase.FindAssets("t:UiSurfaceBakeSettings");
            var settings = new UiSurfaceBakeSettings[guids.Length];
            for (var i = 0; i < guids.Length; i++)
                settings[i] = AssetDatabase.LoadAssetAtPath<UiSurfaceBakeSettings>(AssetDatabase.GUIDToAssetPath(guids[i]));
            try { UiTextureBaker.Bake(options.target, settings); }
            catch (Exception error) { throw new BuildFailedException("UI baking failed: " + error.Message); }
        }

        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.Android) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent(out Bootstrap bootstrap)) continue;
                using var settings = new SerializedObject(bootstrap);
                bool development = (report.summary.options & BuildOptions.Development) != 0;
                var environment = settings.FindProperty("environment");
                var identity = settings.FindProperty("environmentId");
                if (development)
                {
                    string name = Environment.GetEnvironmentVariable("GOLFIE_ENVIRONMENT_NAME");
                    string id = Environment.GetEnvironmentVariable("GOLFIE_ENVIRONMENT_ID");
                    if ((name == null) != (id == null))
                        throw new BuildFailedException("Set both GOLFIE_ENVIRONMENT_NAME and GOLFIE_ENVIRONMENT_ID.");
                    if (name != null)
                    {
                        environment.stringValue = name;
                        identity.stringValue = id;
                    }
                    if (string.IsNullOrWhiteSpace(environment.stringValue) ||
                        string.Equals(environment.stringValue, "production", StringComparison.OrdinalIgnoreCase) ||
                        !Guid.TryParse(identity.stringValue, out var guid) || guid.ToString() == ProductionId)
                        throw new BuildFailedException("A non-production Unity environment is required for development builds.");
                    identity.stringValue = guid.ToString();
                }
                else
                {
                    environment.stringValue = "production";
                    identity.stringValue = ProductionId;
                }

                // Override only the build scene. Keep the authored project number when the build supplies none.
                var project = settings.FindProperty("playProjectNumber");
                string number = Environment.GetEnvironmentVariable("GOLFIE_PLAY_PROJECT_NUMBER");
                if (!string.IsNullOrEmpty(number))
                {
                    if (!long.TryParse(number, out long projectNumber))
                        throw new BuildFailedException("GOLFIE_PLAY_PROJECT_NUMBER must be a 64-bit integer.");
                    project.longValue = projectNumber;
                }
                if (!development && project.longValue <= 0)
                    throw new BuildFailedException("Set GOLFIE_PLAY_PROJECT_NUMBER before building production.");

                settings.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
