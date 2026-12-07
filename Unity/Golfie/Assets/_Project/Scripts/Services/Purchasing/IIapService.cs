using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Golfie.Contracts;

[assembly: InternalsVisibleTo("Golfie.Services")]
[assembly: InternalsVisibleTo("Golfie.EditMode.Tests")]

namespace Golfie.Purchasing
{
	public interface IIapService : IDisposable
	{
		bool IsBusy { get; }
		string StatusMessage { get; }
		event Action StatusChanged;
		/// <summary>
		/// Refreshes Remote Catalog listings for the signed-in player. Returns the number fetched.
		/// </summary>
		Task<int> LoadAsync();

		/// <summary>
		/// Discards prices and prevents a pending refresh from restoring them.
		/// </summary>
		void Invalidate();

		/// <summary>
		/// Returns the selected Google Play listing's current price, or null when unavailable.
		/// </summary>
		string LocalizedPrice(OfferDefinition offer);

		/// <summary>
		/// Opens native checkout only if the displayed price, rules version and eligibility are still current.
		/// A true result means checkout started. It does not mean payment succeeded.
		/// </summary>
		Task<bool> StartPurchaseAsync(OfferDefinition offer, string displayedPrice, int displayedRulesVersion);

		/// <summary>
		/// Reload the authoritative player balance and ownership after delivery.
		/// </summary>
		event Action PurchaseDelivered;
	}
}
