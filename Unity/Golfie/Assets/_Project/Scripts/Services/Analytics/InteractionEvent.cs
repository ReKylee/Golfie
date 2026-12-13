using Golfie.Contracts;

namespace Golfie.Services
{
    internal enum Interaction { AccountLinked, ShopOpened, OfferSelected, AdDisplayed, OfflineClaimsBlocked }

    /// <summary>
    /// Captures intent and provider outcomes without duplicating automatic IAP revenue.
    /// </summary>
    internal sealed class InteractionEvent : AssignedEvent
    {
        internal InteractionEvent(Interaction interaction, string assignment, string hash,
            OfferDefinition offer = null, AdPlacement? placement = null)
            : base("golfie_interaction", assignment, hash)
        {
            SetParameter("interactionType", interaction.ToString());
            SetParameter("catalogListingId", offer?.CatalogListingId ?? string.Empty);
            SetParameter("uSku", offer?.USku ?? string.Empty);
            SetParameter("placement", placement?.ToString() ?? string.Empty);
        }
    }
}
