using System;
using Golfie.Services;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
#if UNITY_ANDROID
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;
#endif

namespace Golfie.Editor
{
    internal sealed class BuildPreprocessor : BuildPlayerProcessor, IProcessSceneWithReport
#if UNITY_ANDROID
        , IPostGenerateGradleAndroidProject
#endif
    {
        private const string ProductionId = "ec4c7b1e-cd6c-4c48-8c53-0f1309bfa6af";
        private const string UmpAppId = "GOLFIE_UMP_APP_ID";

        public override int callbackOrder => -1;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            var options = context.BuildPlayerOptions;
            if (options.target != BuildTarget.Android || (options.options & BuildOptions.Development) != 0) return;
            if (PlayerSettings.GetManagedCodeVariant(NamedBuildTarget.Android) != ManagedCodeVariant.Release ||
                (options.options & BuildOptions.AllowDebugging) != 0)
                throw new BuildFailedException("Android release builds require the Release managed code variant.");
            // Addressables groups can change after the designer last updated Bootstrap.
            try { Economy.EconomyResources.ReadBundledDefinition(verifyContent: true); }
            catch (Exception error) { throw new BuildFailedException("Bundled offline content is unavailable. " + error.Message); }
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

                string adKey = settings.FindProperty("ads").FindPropertyRelative("AndroidAppKey").stringValue;
                if (!string.IsNullOrWhiteSpace(adKey) && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(UmpAppId)))
                    throw new BuildFailedException($"Set {UmpAppId} before enabling LevelPlay ads.");
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
        }

#if UNITY_ANDROID
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            // Edit only the generated launcher. Reconcile the previous value on incremental builds.
            const string key = "com.google.android.gms.ads.APPLICATION_ID";
            XNamespace android = "http://schemas.android.com/apk/res/android";
            string file = Path.Combine(path, "..", "launcher", "src", "main", "AndroidManifest.xml");
            var document = XDocument.Load(file);
            var application = document.Root.Element("application");
            var previous = application.Elements("meta-data").FirstOrDefault(element =>
                (string)element.Attribute(android + "name") == key);
            string value = Environment.GetEnvironmentVariable(UmpAppId)?.Trim();
            if (string.IsNullOrEmpty(value)) value = null;
            if ((string)previous?.Attribute(android + "value") == value) return;
            previous?.Remove();
            if (value != null)
                application.Add(new XElement("meta-data", new XAttribute(android + "name", key),
                    new XAttribute(android + "value", value)));
            document.Save(file);
        }
#endif
    }
}
