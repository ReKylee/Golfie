using System.Threading.Tasks;

namespace Golfie.Economy
{
    public interface IEconomyVerifier
    {
        ValueTask<bool> VerifyAsync(string playerId, EconomyRequest request, string requestHash,
            AttemptState attempt, string proof);
    }
}
