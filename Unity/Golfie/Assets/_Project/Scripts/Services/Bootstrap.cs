using System.Collections;
using Golfie.Courses;
using Golfie.Economy;
using Golfie.Purchasing;
using Golfie.Save;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Audio;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.SceneManagement;

namespace Golfie.Services
{
	public sealed class Bootstrap : MonoBehaviour
	{
#if UNITY_EDITOR
		public static System.Func<Economy.Economy, CourseCatalog,
			(ProfileSaveService Save, ServerEconomyService Economy)> EditorOpenProfile { private get; set; }
#endif
		[SerializeField]
		[Tooltip("Addressable rules and shop catalogs loaded before entering the game.")]
		[ValidateInput("@$value != null && $value.RuntimeKeyIsValid()", "Assign an Addressable Economy Config.")]
		private AssetReferenceT<EconomyConfig> economyAsset;

		[SerializeField]
		[Required]
		[AssetsOnly]
		private CourseConfig courses;

		[SerializeField]
		[Required]
		[AssetsOnly]
		private AudioMixer mixer;

		private void Awake()
		{
			Application.targetFrameRate = 60;
			DontDestroyOnLoad(gameObject);
		}

		private IEnumerator Start()
		{
			if (economyAsset == null || !economyAsset.RuntimeKeyIsValid())
			{
				Debug.LogError("Assign an Addressable Economy Config on Bootstrap.", this);
				yield break;
			}

			var load = economyAsset.LoadAssetAsync();
			yield return load;
			if (load.Status != AsyncOperationStatus.Succeeded || !load.Result)
			{
				Debug.LogError($"Could not load Economy Config {economyAsset.AssetGUID}. {load.OperationException}", this);
				economyAsset.ReleaseAsset();
				yield break;
			}

			var config = new ScriptableObjectConfigService(load.Result, courses);
			ServiceProvider.Config = config;
#if UNITY_EDITOR
			var account = EditorOpenProfile(config.Economy, config.Courses);
			ServiceProvider.Save = account.Save;
			ServiceProvider.Economy = account.Economy;
#elif GOLFIE_DEMO
			var save = new ProfileSaveService(Application.persistentDataPath, "local-demo", demo: true);
			ServiceProvider.Save = save;
			ServiceProvider.Economy = new LocalEconomyService(config.Economy, config.Courses, save);
#else
#error Configure Unity sign-in and Play Integrity before shipping, or define GOLFIE_DEMO for a local-only build.
#endif
			ServiceProvider.Iap?.Dispose();
			ServiceProvider.Iap = new UnityIapService(() => ServiceProvider.Config.Economy.Shop, ServiceProvider.Save);
			ServiceProvider.Settings = new SettingsService(ServiceProvider.Save);
			ServiceProvider.Settings.RestoreVolumes(mixer);
			SceneManager.LoadScene("Game");

			if (ServiceProvider.Economy is not ServerEconomyService server)
				yield break;

			var retry = new WaitForSecondsRealtime(20);
			while (true)
			{
				yield return retry;
				if (!server.IsSyncing && !server.NeedsReview &&
					(!server.Online || ((ProfileSaveService)ServiceProvider.Save).Pending.Count > 0))
					RefreshAccount();
			}
		}

		private static async void RefreshAccount()
		{
			if (ServiceProvider.Economy is not ServerEconomyService server || server.IsSyncing) return;
			try { await server.SyncAsync(); }
			catch (System.Exception error) { Debug.LogException(error); }
		}

		private void OnDestroy()
		{
			if (economyAsset?.IsValid() == true)
				economyAsset.ReleaseAsset();
		}

		private async void OnApplicationPause(bool paused)
		{
			if (!paused)
			{
				RefreshAccount();
				return;
			}
			ServiceProvider.Iap?.Invalidate();
			if (ServiceProvider.Save != null)
				await ServiceProvider.Save.FlushAsync();
		}

		private async void OnApplicationQuit()
		{
			ServiceProvider.Iap?.Dispose();
			if (ServiceProvider.Save != null)
				await ServiceProvider.Save.FlushAsync();
		}
	}
}
