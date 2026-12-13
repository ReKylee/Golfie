using Golfie.Contracts;

namespace Golfie.Services
{
    /// <summary>
    /// Describes a single server-confirmed action, including a gift granted during session opening.
    /// </summary>
    internal sealed class EconomyActionEvent : AssignedEvent
    {
        internal EconomyActionEvent(CommandResult result, string assignment, string hash, GameCommand command = null)
            : base("golfie_economy_action", assignment, hash)
        {
            SetParameter("commandId", result.Id ?? string.Empty);
            SetParameter("commandKind", command?.Kind.ToString() ?? "DailyGift");
            SetParameter("abilityId", command?.AbilityId ?? string.Empty);
            SetParameter("course", command?.CourseId ?? string.Empty);
            SetParameter("catalogListingId", command?.CatalogListingId ?? string.Empty);
            SetParameter("uSku", command?.USku ?? string.Empty);
            SetParameter("tier", command?.Tier ?? 0);
            SetParameter("coinsDelta", result.CoinsDelta);
            SetParameter("diamondsDelta", result.DiamondsDelta);
            SetParameter("xpEarned", result.Xp);
            SetParameter("stars", result.Stars);
            SetParameter("newStickers", result.NewStickers);
            SetParameter("firstClear", result.FirstClear);
            SetParameter("offline", command?.Kind == CommandKind.OfflineWin);
        }
    }
}
