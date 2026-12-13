using Golfie.Contracts;

namespace Golfie.Services
{
    internal enum Interaction { AccountLinked, ShopOpened, OfferSelected, PurchaseFulfilled, AdDisplayed }

    /// <summary>
    /// Captures intent and provider outcomes without duplicating automatic IAP revenue.
    /// </summary>
    internal sealed class InteractionEvent : AssignedEvent
    {
        internal InteractionEvent(Interaction interaction, SessionInfo session, OfferDefinition offer,
            string sku, AdPlacement? placement)
            : base("golfie_interaction", session?.AssignmentId, session?.ConfigAssignmentHash)
        {
            SetParameter("interactionType", interaction.ToString());
            SetParameter("catalogListingId", offer?.CatalogListingId ?? string.Empty);
            SetParameter("uSku", sku ?? offer?.USku ?? string.Empty);
            SetParameter("placement", placement?.ToString() ?? string.Empty);
        }
    }
}
