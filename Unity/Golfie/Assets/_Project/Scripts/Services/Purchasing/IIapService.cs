using System;
using System.Threading.Tasks;
using Golfie.Contracts;

namespace Golfie.Purchasing
{
    public interface IIapService
    {
        bool IsBusy { get; }
        string StatusMessage { get; }
        event Action StatusChanged;

        /// <summary>
        /// Loads the signed-in player's current store prices and returns the number of available listings.
        /// </summary>
        Task<int> LoadAsync();

        /// <summary>
        /// Returns the selected store listing's current price, or null when unavailable.
        /// </summary>
        string LocalizedPrice(OfferDefinition offer);

        /// <summary>
        /// Opens native checkout only if the displayed price, rules version and eligibility are still current.
        /// A true result means checkout started. It does not mean payment succeeded.
        /// </summary>
        Task<bool> StartPurchaseAsync(OfferDefinition offer, string displayedPrice, string displayedRulesVersion);
    }

    /// <summary>
    /// Lifecycle operations owned by the authenticated session.
    /// </summary>
    internal interface IPlayerStore : IIapService, IDisposable
    {
        void Invalidate();
    }

    /// <summary>
    /// Restores paid orders for the signed-in player. Only newly committed grants emit Fulfilled.
    /// </summary>
    internal interface IOrderRecovery
    {
        event Action<PurchaseResult> Fulfilled;
        Task RestoreAsync();
    }
}
