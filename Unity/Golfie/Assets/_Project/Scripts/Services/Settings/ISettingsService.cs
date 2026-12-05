using UnityEngine.Audio;

namespace Golfie.Services
{
	public interface ISettingsService
	{
		void RestoreVolumes(AudioMixer mixer);
		float GetVolume(AudioMixerGroup group);
		void SetVolume(AudioMixerGroup group, float volume);
	}
}