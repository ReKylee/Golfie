using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Contracts;

namespace Golfie.Save
{
    internal sealed partial class PlayerSave
    {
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
            Capacity = value.Capacity, ExpiresAt = value.ExpiresAt,
            AssignmentId = value.AssignmentId, ConfigAssignmentHash = value.ConfigAssignmentHash
        };

        internal static GameCommand Copy(GameCommand value) => value == null ? null : new GameCommand
        {
            Id = value.Id, Kind = value.Kind, RulesVersion = value.RulesVersion,
            AttemptId = value.AttemptId, CourseId = value.CourseId,
            RemainingMoves = value.RemainingMoves, CoinPickups = value.CoinPickups,
            StickerBits = value.StickerBits, Tier = value.Tier,
            CatalogListingId = value.CatalogListingId, USku = value.USku,
            OfflineSlot = value.OfflineSlot, AbilityId = value.AbilityId
        };

        internal static ExecuteBatchRequest Copy(ExecuteBatchRequest value) => value == null ? null : new ExecuteBatchRequest
        {
            BatchId = value.BatchId, ExpectedRevision = value.ExpectedRevision,
            Commands = value.Commands.Select(Copy).ToArray()
        };

        internal static SessionInfo Copy(SessionInfo value) => value == null ? null : new SessionInfo
        {
            Definition = Copy(value.Definition),
            RetainedDefinitions = value.RetainedDefinitions.Select(Copy).ToArray(),
            ConfigAssignmentHash = value.ConfigAssignmentHash, AssignmentId = value.AssignmentId,
            Revision = value.Revision, ServerUnixTime = value.ServerUnixTime,
            AccountId = value.AccountId, ProfileKey = value.ProfileKey, RequiresIntegrity = value.RequiresIntegrity
        };

        private static EconomyDefinition Copy(EconomyDefinition value) => new()
        {
            Version = value.Version, Manifest = Copy(value.Manifest),
            CourseCatalogs = value.CourseCatalogs.Select(catalog => new CourseCatalogDefinition
            {
                Id = catalog.Id,
                Courses = catalog.Courses.Select(course => new CourseDefinition
                {
                    Id = course.Id, PreviousId = course.PreviousId, Approved = course.Approved,
                    MoveLimit = course.MoveLimit, TwoStarMoves = course.TwoStarMoves, ThreeStarMoves = course.ThreeStarMoves,
                    CoinPickups = course.CoinPickups, StickerBits = course.StickerBits
                }).ToArray()
            }).ToArray(),
            Wins = new WinDefinition
            {
                XpCompletion = value.Wins.XpCompletion, XpAdditionalStar = value.Wins.XpAdditionalStar,
                XpFirstCompletion = value.Wins.XpFirstCompletion, XpNewSticker = value.Wins.XpNewSticker,
                CoinsByStars = value.Wins.CoinsByStars.ToArray(), CoinsPerPickup = value.Wins.CoinsPerPickup,
                StickerSlots = value.Wins.StickerSlots, StickersPerPage = value.Wins.StickersPerPage,
                DiamondsPerPage = value.Wins.DiamondsPerPage
            },
            DailyGifts = value.DailyGifts.ToArray(),
            Abilities = value.Abilities.Select(ability => new AbilityDefinition
            {
                Id = ability.Id, Effect = ability.Effect, CoinsPrice = ability.CoinsPrice,
                InitialFreeUses = ability.InitialFreeUses, WeeklyFreeUses = ability.WeeklyFreeUses,
                MaxUsesPerAttempt = ability.MaxUsesPerAttempt
            }).ToArray(),
            Continue = new ContinueDefinition
            {
                ExtraMoves = value.Continue.ExtraMoves, DiamondPrices = value.Continue.DiamondPrices.ToArray()
            },
            Progression = new ProgressionDefinition
            {
                InitialRequirement = value.Progression.InitialRequirement,
                Growth = value.Progression.Growth, MaximumRequirement = value.Progression.MaximumRequirement,
                Ranks = value.Progression.Ranks.ToArray()
            },
            Club = new ClubDefinition
            {
                PortalTier = value.Club.PortalTier, WindFieldTier = value.Club.WindFieldTier, GoldTier = value.Club.GoldTier,
                Tiers = value.Club.Tiers.ToArray()
            },
            Catalogs = value.Catalogs.Select(catalog => new CatalogDefinition
            {
                Id = catalog.Id, Window = Copy(catalog.Window),
                Items = catalog.Items.Select(item => new ItemDefinition
                {
                    USku = item.USku, Grants = item.Grants.ToArray()
                }).ToArray(),
                Offers = catalog.Offers.Select(offer => new OfferDefinition
                {
                    CatalogListingId = offer.CatalogListingId, USku = offer.USku, Kind = offer.Kind,
                    CoinsPrice = offer.CoinsPrice, DiamondsPrice = offer.DiamondsPrice, Window = Copy(offer.Window)
                }).ToArray()
            }).ToArray()
        };

        private static EconomyManifest Copy(EconomyManifest value) => value == null ? null : new()
        {
            Version = value.Version, Progression = value.Progression, Wins = value.Wins,
            DailyGifts = value.DailyGifts, Club = value.Club, Continue = value.Continue,
            Abilities = value.Abilities.ToArray(), CourseCatalogs = value.CourseCatalogs.ToArray(),
            Catalogs = value.Catalogs.ToArray()
        };

        private static SaleDefinition Copy(SaleDefinition value) => new()
        {
            Kind = value.Kind, StartsAt = value.StartsAt,
            DurationSeconds = value.DurationSeconds, FirstWinCourseId = value.FirstWinCourseId
        };
    }
}
