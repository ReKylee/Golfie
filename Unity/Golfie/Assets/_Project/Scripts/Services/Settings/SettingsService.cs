using System;
using UnityEngine;
using UnityEngine.Audio;

namespace Golfie.Services
{
    /// <summary>
    /// Device preferences. Player progress is owned by ISaveService.
    /// </summary>
    public sealed class SettingsService : ISettingsService
    {
        private const string MusicVolume = "Golfie_music_volume";
        private const string SfxVolume = "Golfie_sfx_volume";
        private readonly string _environment;

        public SettingsService(string environment)
        {
            if (string.IsNullOrWhiteSpace(environment))
                throw new ArgumentException("A Unity environment is required.", nameof(environment));
            _environment = environment;
        }

        public void RestoreVolumes(AudioMixer mixer)
        {
            if (!mixer) throw new ArgumentNullException(nameof(mixer));
            foreach (AudioMixerGroup group in mixer.FindMatchingGroups("Master"))
                if (group.name != "Master") ApplyVolume(group, GetVolume(group));
        }

        public float GetVolume(AudioMixerGroup group)
        {
            if (!group) throw new ArgumentNullException(nameof(group));
            float volume = PlayerPrefs.GetFloat(VolumeKey(group.name), 1f);
            return float.IsNaN(volume) || float.IsInfinity(volume) ? 1f : Mathf.Clamp01(volume);
        }

        public void SetVolume(AudioMixerGroup group, float volume)
        {
            if (!group) throw new ArgumentNullException(nameof(group));
            if (float.IsNaN(volume) || float.IsInfinity(volume))
                throw new ArgumentOutOfRangeException(nameof(volume));
            volume = Mathf.Clamp01(volume);
            ApplyVolume(group, volume);
            PlayerPrefs.SetFloat(VolumeKey(group.name), volume);
        }

        public bool GetAnalyticsConsent(string playerId) =>
            PlayerPrefs.GetInt(ConsentKey(playerId), 0) == 1;

        public void SetAnalyticsConsent(string playerId, bool enabled)
        {
            PlayerPrefs.SetInt(ConsentKey(playerId), enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void Flush() => PlayerPrefs.Save();

        private string ConsentKey(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
                throw new ArgumentException("An authenticated player is required.", nameof(playerId));
            return $"Golfie_analytics_{_environment}_{playerId}";
        }

        private static string VolumeKey(string groupName) => groupName switch
        {
            "Music" => MusicVolume,
            "SFX" => SfxVolume,
            _ => throw new ArgumentException($"Unknown mixer group: {groupName}", nameof(groupName))
        };

        private static void ApplyVolume(AudioMixerGroup group, float volume)
        {
            float decibels = 20f * Mathf.Log10(Mathf.Clamp(volume, 0.0001f, 1f));
            if (!group.audioMixer.SetFloat(group.name, decibels))
                Debug.LogError($"Expose the {group.name} group attenuation under its group name.", group);
        }
    }
}
