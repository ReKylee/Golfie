using System;
using System.Collections.Generic;
using Golfie.Contracts;

namespace Golfie.Save
{
    internal sealed partial class PlayerSave
    {
        // Only mutable data crossing the service boundary needs a detached copy.
        internal static GameCommand Copy(GameCommand value) => new()
        {
            Id = value.Id, Kind = value.Kind, RulesVersion = value.RulesVersion,
            AttemptId = value.AttemptId, CourseId = value.CourseId,
            RemainingMoves = value.RemainingMoves, CoinPickups = value.CoinPickups,
            StickerBits = value.StickerBits, Tier = value.Tier, AbilityId = value.AbilityId,
            CatalogListingId = value.CatalogListingId, USku = value.USku, OfflineSlot = value.OfflineSlot
        };

        internal static AttemptData Copy(AttemptData value) => value == null ? null : new AttemptData
        {
            Id = value.Id, CourseId = value.CourseId, RulesVersion = value.RulesVersion,
            StartedAt = value.StartedAt, Continues = value.Continues,
            AbilityUses = new Dictionary<string, int>(value.AbilityUses, StringComparer.Ordinal),
            AssignmentId = value.AssignmentId, ConfigAssignmentHash = value.ConfigAssignmentHash
        };

        internal static OfflinePermit Copy(OfflinePermit value) => value == null ? null : new OfflinePermit
        {
            Id = value.Id, RulesVersion = value.RulesVersion, NextSlot = value.NextSlot,
            Capacity = value.Capacity, ExpiresAt = value.ExpiresAt, Deadlines = Copy(value.Deadlines),
            EligibleCourses = (string[])value.EligibleCourses.Clone(),
            AssignmentId = value.AssignmentId, ConfigAssignmentHash = value.ConfigAssignmentHash
        };

        internal static SessionInfo View(SessionInfo value) => new()
        {
            Selection = value.Selection,
            RetainedSelections = (string[])value.RetainedSelections.Clone(),
            Definition = value.Definition,
            RetainedDefinitions = (EconomyDefinition[])value.RetainedDefinitions.Clone(),
            ConfigAssignmentHash = value.ConfigAssignmentHash, AssignmentId = value.AssignmentId,
            ServerUnixTime = value.ServerUnixTime, RevisionAtOpen = value.RevisionAtOpen,
            AssignmentEndsAt = value.AssignmentEndsAt, Deadlines = Copy(value.Deadlines),
            AccountId = value.AccountId, ProfileKey = value.ProfileKey, RequiresIntegrity = value.RequiresIntegrity
        };

        private static Dictionary<string, long> Copy(Dictionary<string, long> values) =>
            values == null ? null : new Dictionary<string, long>(values, StringComparer.Ordinal);
    }
}
