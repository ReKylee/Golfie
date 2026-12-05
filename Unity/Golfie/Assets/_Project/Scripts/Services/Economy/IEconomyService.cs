using System.Threading.Tasks;

namespace Golfie.Economy
{
    public interface IEconomyService
    {
        ValueTask<EconomyReceipt> ExecuteAsync(EconomyRequest request);
    }
}
