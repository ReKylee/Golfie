using _Project.Scripts.Services.Config;
using _Project.Scripts.Services.Save;
using _Project.Scripts.Services.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace _Project.Scripts.Services
{
    public class Bootstrap : MonoBehaviour
    {
        // Start is called once before the first execution of Update after the MonoBehaviour is created
        private void Awake()
        {
            DontDestroyOnLoad(gameObject);

            ServiceProvider.Save = new PlayerPrefsSaveService();
            ServiceProvider.Config = new ScriptableObjectConfigService();
            ServiceProvider.Settings = new SettingsService(ServiceProvider.Save);

            Debug.Log("Bootstrap ServiceProvider loaded");
            SceneManager.LoadScene("Game");
        }

        private async void OnApplicationPause(bool paused)
        {
            if (paused)
                await ServiceProvider.Save.FlushAsync();
        }
    }
}