using System;
using Golfie.Save;
using UnityEngine;
using UnityEngine.Audio;

namespace _Project.Scripts.Services.Settings
{
	public sealed class SettingsService : ISettingsService
	{
		private readonly ISaveService _save;

		public SettingsService(ISaveService save)
		{
			_save = save ?? throw new ArgumentNullException(nameof(save));
		}

		public void RestoreVolumes(AudioMixer mixer)
		{
			foreach (AudioMixerGroup group in mixer.FindMatchingGroups("Master"))
				if (group.name != "Master")
					ApplyVolume(group, GetVolume(group));
		}

		public float GetVolume(AudioMixerGroup group) =>
			_save.Load(SaveKeys.Volume(group.name));

		public void SetVolume(AudioMixerGroup group, float volume)
		{
			PreferenceKey<float> key = SaveKeys.Volume(group.name);
			volume = Mathf.Clamp01(volume);
			ApplyVolume(group, volume);
			_save.Save(key, volume);
		}

		// Each group's attenuation is exposed under its group name.
		private static void ApplyVolume(AudioMixerGroup group, float volume)
		{
			float db = 20f * Mathf.Log10(Mathf.Clamp(volume, 0.0001f, 1f));
			if (!group.audioMixer.SetFloat(group.name, db))
				Debug.LogError($"Expose the {group.name} group attenuation under its group name.", group);
		}
	}
}