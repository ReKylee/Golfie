using System.Threading;
using System.Threading.Tasks;

namespace _Project.Scripts.Services.Settings
{
    public interface ISettingsService
    {
        void SetMusicVolume (float new_volume);
        void SetSfxVolume (float new_volume);
    }
}