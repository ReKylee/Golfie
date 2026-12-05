using System.Threading.Tasks;

namespace Golfie.Economy
{
    public interface IEconomyVerifier
    {
        ValueTask<bool> VerifyAsync(string requestHash, string proof);
    }
}
