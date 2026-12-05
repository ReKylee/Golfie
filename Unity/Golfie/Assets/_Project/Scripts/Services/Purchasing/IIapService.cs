using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Golfie.Economy;

[assembly: InternalsVisibleTo("Golfie.Services")]
[assembly: InternalsVisibleTo("Golfie.EditMode.Tests")]

namespace Golfie.Purchasing
{
	public interface IIapService : IDisposable
	{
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
		string LocalizedPrice(IapOffer offer);

		/// <summary>
		/// Opens native checkout only if the displayed price and eligibility are still current.
		/// A true result means checkout started. It does not mean payment succeeded.
		/// </summary>
		Task<bool> StartPurchaseAsync(IapOffer offer, string displayedPrice);

		/// <summary>
		/// Reload the authoritative player balance and ownership after delivery.
		/// </summary>
		event Action PurchaseDelivered;
	}
}
