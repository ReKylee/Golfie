using Golfie.Contracts;

namespace Golfie.Services
{
    internal sealed class EconomyActionEvent : Unity.Services.Analytics.Event
    {
        internal EconomyActionEvent(GameCommand command, CommandResult result, string assignmentId,
            string configAssignmentHash) : base("golfie_economy_action")
        {
            SetParameter("commandId", command.Id);
            SetParameter("commandKind", command.Kind.ToString());
            SetParameter("abilityId", command.AbilityId ?? string.Empty);
            SetParameter("courseId", command.CourseId ?? string.Empty);
            SetParameter("rulesVersion", command.RulesVersion);
            SetParameter("coinsDelta", result.CoinsDelta);
            SetParameter("diamondsDelta", result.DiamondsDelta);
            SetParameter("xpEarned", result.Xp);
            SetParameter("stars", result.Stars);
            SetParameter("firstClear", result.FirstClear);
            SetParameter("offline", command.Kind == CommandKind.OfflineWin);
            SetParameter("catalogListingId", command.CatalogListingId ?? string.Empty);
            SetParameter("uSku", command.USku ?? string.Empty);
            SetParameter("assignmentId", assignmentId ?? string.Empty);
            SetParameter("configAssignmentHash", configAssignmentHash ?? string.Empty);
        }
    }
}
