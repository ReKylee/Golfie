using Golfie.Contracts;

namespace Golfie.Services
{
    /// <summary>
    /// Records round activity and attributes grants only to confirmed server results.
    /// </summary>
    internal sealed class EconomyActionEvent : AssignedEvent
    {
        internal EconomyActionEvent(CommandResult result, string assignment, string hash, GameCommand command = null)
            : base("golfie_economy_action", assignment, hash)
        {
            bool applied = result.Status == CommandStatus.Applied;
            string kind = applied ? command?.Kind.ToString() ?? "DailyGift" : "OfflineWinRejected";
            Populate(result.Id, kind, command?.CourseId, command?.Kind == CommandKind.OfflineWin,
                command, applied ? result : null);
        }

        internal EconomyActionEvent(PurchaseResult purchase)
            : base("golfie_economy_action", purchase.AssignmentId, purchase.ConfigAssignmentHash)
        {
            Populate($"iap_{purchase.Revision}", "PurchaseFulfilled", null, false, purchase: purchase);
        }

        internal EconomyActionEvent(AdPlacement placement, AdReceipt receipt)
            : base("golfie_economy_action", receipt.AssignmentId, receipt.ConfigAssignmentHash)
        {
            Populate($"ad_{receipt.Revision}", $"AdReward{placement}", null, false, reward: receipt.Reward);
        }

        internal EconomyActionEvent(AttemptData attempt, CommandKind kind)
            : base("golfie_economy_action", attempt.AssignmentId, attempt.ConfigAssignmentHash)
        {
            // A local begin and abandon share one attempt ID. Neither action spends a permit slot.
            Populate($"{kind}_{attempt.Id}", kind.ToString(), attempt.CourseId, true);
        }

        private void Populate(string id, string kind, string course, bool offline,
            GameCommand command = null, CommandResult grant = null, PurchaseResult purchase = null,
            RewardDefinition reward = default)
        {
            SetParameter("commandId", id ?? string.Empty);
            SetParameter("commandKind", kind);
            SetParameter("abilityId", command?.AbilityId ?? string.Empty);
            SetParameter("course", course ?? string.Empty);
            SetParameter("catalogListingId", command?.CatalogListingId ?? purchase?.CatalogListingId ?? string.Empty);
            SetParameter("uSku", command?.USku ?? purchase?.USku ?? string.Empty);
            SetParameter("tier", command?.Tier ?? 0);
            SetParameter("coinsDelta", grant?.CoinsDelta ?? purchase?.CoinsDelta ?? reward.Coins);
            SetParameter("diamondsDelta", grant?.DiamondsDelta ?? purchase?.DiamondsDelta ?? reward.Diamonds);
            SetParameter("xpEarned", grant?.Xp ?? 0);
            SetParameter("stars", grant?.Stars ?? 0);
            SetParameter("newStickers", grant?.NewStickers ?? 0);
            SetParameter("firstClear", grant?.FirstClear ?? false);
            SetParameter("offline", offline);
        }
    }
}
