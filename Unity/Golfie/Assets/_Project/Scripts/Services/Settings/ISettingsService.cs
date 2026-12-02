using System.Threading;
using System.Threading.Tasks;

namespace _Project.Scripts.Services.Settings
{
    public interface ISettingsService
    {
        ValueTask<float> GetMusicVolumeAsync(CancellationToken cancellationToken = default);
        ValueTask<float> GetSfxVolumeAsync(CancellationToken cancellationToken = default);
        ValueTask SetMusicVolumeAsync(float volume, CancellationToken cancellationToken = default);
        ValueTask SetSfxVolumeAsync(float volume, CancellationToken cancellationToken = default);
    }
}
