using _Project.Scripts.Services;
using _Project.Scripts.Services.Settings;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>Shows a volume from the settings service. Wire the slider's On Value Changed to <see cref="Set" />.</summary>
    [RequireComponent(typeof(Slider))]
    public sealed class VolumeSlider : MonoBehaviour
    {
        private enum Channel { Music, Sound }

        [SerializeField] private Channel channel;

        private async void OnEnable()
        {
            ISettingsService settings = ServiceProvider.Settings;
            float volume = channel == Channel.Music ? await settings.GetMusicVolumeAsync() : await settings.GetSfxVolumeAsync();
            if (this)
                GetComponent<Slider>().SetValueWithoutNotify(volume);
        }

        public async void Set(float volume)
        {
            ISettingsService settings = ServiceProvider.Settings;
            if (channel == Channel.Music)
                await settings.SetMusicVolumeAsync(volume);
            else
                await settings.SetSfxVolumeAsync(volume);
        }
    }
}
