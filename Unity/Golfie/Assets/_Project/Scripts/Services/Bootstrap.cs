using _Project.Scripts.Services.Config;
using _Project.Scripts.Services.Settings;
using Golfie.Courses;
using Golfie.Economy;
using Golfie.Save;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace _Project.Scripts.Services
{
	public sealed class Bootstrap : MonoBehaviour
	{
		[SerializeField]
		[Required]
		[AssetsOnly]
		private EconomyConfig economy;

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

		private void Start()
		{
#if UNITY_EDITOR || GOLFIE_DEMO
			PlayerPrefsSaveService save = new();
			ServiceProvider.Save = save;
			var config = new ScriptableObjectConfigService(economy, courses);
			ServiceProvider.Config = config;
			ServiceProvider.Economy = new LocalEconomyService(config.Economy, config.Courses, save);
#else
#error Configure the authenticated economy client or define GOLFIE_DEMO for a local-only build.
#endif
			ServiceProvider.Settings = new SettingsService(ServiceProvider.Save);
			ServiceProvider.Settings.RestoreVolumes(mixer);
			SceneManager.LoadScene("Game");
		}

		private async void OnApplicationPause(bool paused)
		{
			if (paused && ServiceProvider.Save != null)
				await ServiceProvider.Save.FlushAsync();
		}

		private async void OnApplicationQuit()
		{
			if (ServiceProvider.Save != null)
				await ServiceProvider.Save.FlushAsync();
		}
	}
}
