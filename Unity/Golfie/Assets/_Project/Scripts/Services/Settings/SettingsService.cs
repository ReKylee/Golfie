#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using _Project.Scripts.Services.Save;
using UnityEngine;

namespace _Project.Scripts.Services.Settings
{
    // shortcut: volumes are stored but not applied to any audio yet; route them to an AudioMixer once the game has sound.
    public sealed class SettingsService : ISettingsService
    {
        private readonly ISaveService _save;

        public SettingsService(ISaveService save) => _save = save ?? throw new ArgumentNullException(nameof(save));

        public ValueTask<float> GetMusicVolumeAsync(CancellationToken cancellationToken = default) =>
            _save.LoadAsync(SaveKeys.MusicVolume, cancellationToken);

        public ValueTask<float> GetSfxVolumeAsync(CancellationToken cancellationToken = default) =>
            _save.LoadAsync(SaveKeys.SfxVolume, cancellationToken);

        public ValueTask SetMusicVolumeAsync(float volume, CancellationToken cancellationToken = default) =>
            _save.SaveAsync(SaveKeys.MusicVolume, Mathf.Clamp01(volume), cancellationToken);

        public ValueTask SetSfxVolumeAsync(float volume, CancellationToken cancellationToken = default) =>
            _save.SaveAsync(SaveKeys.SfxVolume, Mathf.Clamp01(volume), cancellationToken);
    }
}
