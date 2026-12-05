using System.Collections.Generic;
using System.Threading.Tasks;

namespace Golfie.Economy
{
    public interface IWalletServer
    {
        string PlayerId { get; }
        Task<(int RulesVersion, EconomyReceipt Receipt, Dictionary<string, int> Values)> ReadAsync();
        Task<EconomyReceipt> SendAsync(EconomyRequest request);
    }
}
