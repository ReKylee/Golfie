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
        private readonly string _scope;
        private readonly string _practiceKey;
        private AgeGroup _age;
        private string _activePlayer, _nextPractice;
        private bool _volumeChanged;

        public SettingsService(string environmentId)
        {
            _scope = $"Golfie.{Application.cloudProjectId}.{environmentId}";
            _practiceKey = _scope + ".practice";
            SelectProfile((AgeGroup)PlayerPrefs.GetInt(AgePolicy.PreferenceKey));
        }

        private void SelectProfile(AgeGroup age)
        {
            _age = age;
            _activePlayer = age.AllowsCloudPlay() ? PlayerPrefs.GetString(_scope, null) : null;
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
                SelectProfile(value);
                PlayerPrefs.SetInt(AgePolicy.PreferenceKey, (int)value);
                Commit();
                AgeChanged?.Invoke();
            }
        }

        // This is a map bookmark. It never enters an account save, unlocks a course or earns stars.
        public string NextPracticeCourse
        {
            get => _nextPractice ??= PlayerPrefs.GetString(_practiceKey);
            set
            {
                if (_nextPractice == value) return;
                _nextPractice = value;
                PlayerPrefs.SetString(_practiceKey, value);
                Commit();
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

        public bool DoNotSell
        {
            get => PlayerPrefs.GetInt(ChoiceKey(_activePlayer, "doNotSell"), 1) != 0;
            set => SaveChoice(ChoiceKey(_activePlayer, "doNotSell"), value);
        }

        private string ChoiceKey(string player, string setting) => $"{_scope}.{player}.{setting}";

        public bool GetAnalyticsConsent(string playerId) => PlayerPrefs.GetInt(ChoiceKey(playerId, "analytics")) == 1;

        public void SetAnalyticsConsent(string playerId, bool enabled) => SaveChoice(ChoiceKey(playerId, "analytics"), enabled);

        private void SaveChoice(string key, bool enabled)
        {
            PlayerPrefs.SetInt(key, enabled ? 1 : 0);
            Commit();
        }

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
