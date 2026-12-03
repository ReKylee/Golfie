using Sirenix.OdinInspector;
using UnityEngine.Audio;
using _Project.Scripts.Services;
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
        private Slider _slider;

        private void Awake() => _slider = GetComponent<Slider>();

        private void OnEnable() => _slider.SetValueWithoutNotify(ServiceProvider.Settings.GetVolume(group));

        public void Set(float volume) => ServiceProvider.Settings.SetVolume(group, volume);
    }
}
