using System;
using UnityEngine.Audio;

namespace Golfie.Services
{
    /// <summary>
    /// Local device choices and the account whose committed installation opens offline.
    /// </summary>
    public interface ISettingsService
    {
        AgeGroup Age { get; set; }
        event Action AgeChanged;
        string NextPracticeCourse { get; set; }
        string ActivePlayer { get; set; }
        bool DoNotSell { get; set; }
        void RestoreVolumes(AudioMixer mixer);
        float GetVolume(AudioMixerGroup group);
        void SetVolume(AudioMixerGroup group, float volume);
        bool GetAnalyticsConsent(string playerId);
        void SetAnalyticsConsent(string playerId, bool enabled);
        void Flush();
    }
}
