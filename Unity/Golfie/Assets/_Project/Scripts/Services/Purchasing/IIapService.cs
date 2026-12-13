using System;
using System.Threading.Tasks;
using Golfie.Contracts;

namespace Golfie.Purchasing
{
    public interface IIapService : IDisposable
    {
        bool IsBusy { get; }
        string StatusMessage { get; }
        event Action StatusChanged;

        /// <summary>
        /// Loads the signed-in player's current store prices and returns the number of available listings.
        /// </summary>
        Task<int> LoadAsync();

        /// <summary>
        /// Returns the selected Google Play listing's current price, or null when unavailable.
        /// </summary>
        string LocalizedPrice(OfferDefinition offer);

        /// <summary>
        /// Opens native checkout only if the displayed price, rules version and eligibility are still current.
        /// A true result means checkout started. It does not mean payment succeeded.
        /// </summary>
        Task<bool> StartPurchaseAsync(OfferDefinition offer, string displayedPrice, string displayedRulesVersion);

        /// <summary>
        /// Raised after durable save adoption and successful native confirmation.
        /// </summary>
        event Action PurchaseDelivered;
    }

    /// <summary>
    /// Lifecycle operations owned by the authenticated session.
    /// </summary>
    internal interface IPlayerStore : IIapService
    {
        event Action<string> Fulfilled;
        Task RestoreAsync();
        void Invalidate();
    }
}
