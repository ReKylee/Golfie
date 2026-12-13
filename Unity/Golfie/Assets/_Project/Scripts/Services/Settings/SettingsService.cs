using System;
using UnityEngine;
using UnityEngine.Audio;

namespace Golfie.Services
{
    /// <summary>
    /// Persists device preferences without writing progress or authentication credentials.
    /// </summary>
    public sealed class SettingsService : ISettingsService
    {
        private const string AgeKey = "Golfie.age";
        private readonly string _scope;
        private AgeGroup _age;
        private string _activePlayer;
        private bool _volumeChanged;

        public SettingsService(string environmentId)
        {
            _scope = $"Golfie.{Application.cloudProjectId}.{environmentId}";
            _age = (AgeGroup)PlayerPrefs.GetInt(AgeKey);
            if (_age is AgeGroup.Adult or AgeGroup.Teen)
                _activePlayer = PlayerPrefs.GetString(_scope, null);
        }

        public event Action AgeChanged;

        public AgeGroup Age
        {
            get => _age;
            set
            {
                if (_age == value) return;
                if (_age != AgeGroup.Unknown || value is not (AgeGroup.Under13 or AgeGroup.Teen or AgeGroup.Adult))
                    throw new InvalidOperationException("Choose an age range once on this device.");
                _age = value;
                PlayerPrefs.SetInt(AgeKey, (int)value);
                Commit();
                AgeChanged?.Invoke();
            }
        }

        // Select the offline installation before initializing UGS. This value never authorizes a request.
        public string ActivePlayer
        {
            get => _activePlayer;
            set
            {
                if (_activePlayer == value) return;
                _activePlayer = value;
                PlayerPrefs.SetString(_scope, value);
                Commit();
            }
        }

        public bool GetAnalyticsConsent(string playerId) => PlayerPrefs.GetInt(ConsentKey(playerId)) == 1;

        public void SetAnalyticsConsent(string playerId, bool enabled)
        {
            PlayerPrefs.SetInt(ConsentKey(playerId), enabled ? 1 : 0);
            Commit();
        }

        private string ConsentKey(string playerId) => $"{_scope}.{playerId}.analytics";

        public void RestoreVolumes(AudioMixer mixer)
        {
            foreach (var group in mixer.FindMatchingGroups("Master"))
                if (group.name != "Master") Apply(group, GetVolume(group));
        }

        public float GetVolume(AudioMixerGroup group) =>
            Mathf.Clamp01(PlayerPrefs.GetFloat(group.name, 1f));

        public void SetVolume(AudioMixerGroup group, float volume)
        {
            if (float.IsNaN(volume)) throw new ArgumentOutOfRangeException(nameof(volume));
            volume = Mathf.Clamp01(volume);
            Apply(group, volume);
            PlayerPrefs.SetFloat(group.name, volume);
            _volumeChanged = true;
        }

        private static void Apply(AudioMixerGroup group, float volume)
        {
            float decibels = 20f * Mathf.Log10(Mathf.Max(volume, 0.0001f));
            if (!group.audioMixer.SetFloat(group.name, decibels))
                Debug.LogError($"Expose the {group.name} group attenuation under its group name.", group);
        }

        public void Flush()
        {
            if (_volumeChanged) Commit();
        }

        private void Commit()
        {
            PlayerPrefs.Save();
            _volumeChanged = false;
        }
    }
}
