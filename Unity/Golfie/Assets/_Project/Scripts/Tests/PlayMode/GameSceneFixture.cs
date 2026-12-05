using System.Collections;
using System.IO;
using Golfie.Courses;
using Golfie.Save;
using Golfie.Services;
using SettingsService = Golfie.Services.SettingsService;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Golfie.Economy.Tests
{
    public sealed class GameSceneStartup : IPrebuildSetup, IPostBuildCleanup
    {
        private const string Startup = "Golfie.Tests.Startup";

        // Start with the runner's scene. Bootstrap would use the player's actual save.
        public void Setup()
        {
            SessionState.SetString(Startup, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            EditorSceneManager.playModeStartScene =
                AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneManager.GetActiveScene().path);
        }

        public void Cleanup()
        {
            string path = SessionState.GetString(Startup, "");
            EditorSceneManager.playModeStartScene = path.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            SessionState.EraseString(Startup);
        }
    }

    [PrebuildSetup(typeof(GameSceneStartup)), PostBuildCleanup(typeof(GameSceneStartup))]
    public abstract class GameSceneFixture
    {
        private string _directory;
        protected AssetReferenceT<EconomyConfig> ConfigReference { get; set; }

        protected CourseConfig Configure(EconomyConfig config)
        {
            var courses = AssetDatabase.LoadAssetAtPath<CourseConfig>("Assets/_Project/Data/Config/CourseConfig.asset");
            _directory = Path.Combine(Path.GetTempPath(), $"Golfie_Test_{System.Guid.NewGuid():N}");
            var save = new ProfileSaveService(_directory, "tester", demo: true);
            ServiceProvider.Config = new ScriptableObjectConfigService(config, courses);
            ServiceProvider.Save = save;
            ServiceProvider.Settings = new SettingsService(save);
            ServiceProvider.Economy = new LocalEconomyService(config.Economy, courses.Courses, save);
            return courses;
        }

        protected static T Field<T>(Component component, string name) where T : Object
        {
            using var serialized = new SerializedObject(component);
            return (T)serialized.FindProperty(name).objectReferenceValue;
        }

        [UnityTearDown]
        public IEnumerator CloseMap()
        {
            if (SceneManager.GetSceneByName("Game").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Game");
            ServiceProvider.Save = null;
            ServiceProvider.Settings = null;
            ServiceProvider.Economy = null;
            ServiceProvider.Iap = null;
            ServiceProvider.Config = null;
            if (ConfigReference?.IsValid() == true)
                ConfigReference.ReleaseAsset();
            ConfigReference = null;
            if (_directory != null && Directory.Exists(_directory))
                Directory.Delete(_directory, true);
        }
    }
}
