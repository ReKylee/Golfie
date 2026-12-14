using Sirenix.OdinInspector;
using UnityEngine.Audio;
using Golfie.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Controls the assigned mixer group. Wire the slider's On Value Changed to <see cref="Set" />.
    /// </summary>
    [RequireComponent(typeof(Slider))]
    public sealed class VolumeSlider : MonoBehaviour
    {
        [SerializeField, Required, AssetsOnly] private AudioMixerGroup group;
        [SerializeField, Required] private TMP_Text percentage;
        private Slider _slider;

        private void Awake() => _slider = GetComponent<Slider>();

        private void OnEnable()
        {
            _slider.SetValueWithoutNotify(ServiceProvider.Settings.GetVolume(group));
            ShowVolume(_slider.value);
        }

        public void Set(float volume)
        {
            ServiceProvider.Settings.SetVolume(group, volume);
            ShowVolume(volume);
        }

        private void ShowVolume(float volume) => percentage.SetText("{0}%", Mathf.RoundToInt(100f * volume));
    }
}
