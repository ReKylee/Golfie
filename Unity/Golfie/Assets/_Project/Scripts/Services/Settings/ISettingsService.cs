using UnityEngine.Audio;

namespace _Project.Scripts.Services.Settings
{
	public interface ISettingsService
	{
		void RestoreVolumes(AudioMixer mixer);
		float GetVolume(AudioMixerGroup group);
		void SetVolume(AudioMixerGroup group, float volume);
	}
}