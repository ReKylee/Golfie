using Golfie.Contracts;

namespace Golfie.Services
{
    /// <summary>
    /// Consent, data removal and interactions that originate in the player interface.
    /// </summary>
    public interface IAnalyticsService
    {
        bool Available { get; }
        bool Enabled { get; }
        string PrivacyUrl { get; }
        void SetEnabled(bool enabled);
        void RequestDataDeletion();
        void RecordShopOpened();
        void RecordOfferSelected(OfferDefinition offer);
    }
}
