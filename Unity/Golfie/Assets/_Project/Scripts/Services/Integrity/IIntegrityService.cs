using System.Threading.Tasks;

namespace Golfie.Services
{
    /// <summary>
    /// Issues a fresh integrity proof for a single authenticated save or purchase request.
    /// </summary>
    public interface IIntegrityService
    {
        Task<string> RequestAsync(string requestHash);
    }
}
