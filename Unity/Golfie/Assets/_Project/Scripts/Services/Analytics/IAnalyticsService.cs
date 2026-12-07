namespace Golfie.Services
{
    /// <summary>
    ///     Controls the current player's analytics consent and exposes the game's privacy contact.
    /// </summary>
    public interface IAnalyticsService
    {
        /// <summary>
        ///     Whether consent can be granted for the current authenticated player.
        /// </summary>
        bool Available { get; }

        /// <summary>
        ///     The player's saved consent choice on this device.
        /// </summary>
        bool Enabled { get; }

        string PrivacyEmail { get; }
        string PrivacyUrl { get; }
        void SetEnabled(bool enabled);
        void RequestDataDeletion();
    }
}
