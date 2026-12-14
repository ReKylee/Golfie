#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class EconomyRulesTests
    {
        internal const string Selection = "golfie_ability_magnet_v1,golfie_ability_undo_v1,golfie_advertising_v1," +
            "golfie_club_v1,golfie_continue_v1,golfie_courses_core_v1,golfie_daily_gifts_v1,golfie_progression_v1," +
            "golfie_shop_core_v1,golfie_wins_v1";
        private const long Now = 1_800_000_000;
        private const string Sku = "com.theclub.golfie.skin.green";

        [Test]
        public void ActiveRulesRequireAKnownCommandAndLiveTerms()
        {
            var request = Claims(Guid.NewGuid().ToString("N"), Selection, 1);
            var command = request.Commands[0];
            command.Kind = CommandKind.Begin;
            var rules = Definition();
            var deadlines = new Dictionary<string, long> { ["courses_core"] = Now };
            var authority = EconomyBatch.Classify(request);
            Assert.That(EconomyBatch.ActiveTermsMatch(authority, command, rules, deadlines, Now - 1), Is.True);
            Assert.That(EconomyBatch.ActiveTermsMatch(authority, command, rules, deadlines, Now), Is.False);

            command.Kind = (CommandKind)int.MaxValue;
            Assert.That(EconomyBatch.Classify(request), Is.EqualTo(CommandAuthority.Invalid));
        }

        [Test]
        public void HomeMaintenanceDoesNotReissueWeeklySlotsOrPayTheSameGiftTwice()
        {
            var data = new PlayerData(new());
            var definition = Definition();
            var session = new SessionInfo { ServerUnixTime = Now, Deadlines = new Dictionary<string, long>() };
            SessionRewards.Open(data, definition, session);
            var permit = data.LoadRecord(SaveKeys.Offline);
            Assert.That(session.Gift.CoinsDelta, Is.EqualTo(50));
            Assert.That(permit.Capacity, Is.EqualTo(6));
            Assert.That(permit.ExpiresAt, Is.EqualTo(Now + 7 * 86400));
            permit.NextSlot = 4;
            var next = Definition();
            next.Version = Selection.Replace("shop_core_v1", "shop_core_v2");
            var reopened = new PlayerData(new(data.Changes));
            SessionRewards.Open(reopened, next, new SessionInfo
            {
                ServerUnixTime = Now, Deadlines = new Dictionary<string, long> { ["shop_core"] = Now + 50 }
            });
            Assert.That(reopened.Changes, Is.Empty);
            Assert.That(reopened.LoadRecord(SaveKeys.Offline).NextSlot, Is.EqualTo(4));
            Assert.That(reopened.Load(SaveKeys.Coins), Is.EqualTo(50));
        }

        [TestCase("shop_core", true)]
        [TestCase("courses_other", true)]
        [TestCase("courses_core", false)]
        [TestCase("progression", false)]
        [TestCase("wins", false)]
        public void OnlyApplicableTermsCanInvalidateOfflineWin(string changed, bool eligible)
        {
            var definition = Definition();
            var permit = new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), EligibleCourses = new[] { "1" },
                ExpiresAt = Now + 60, Capacity = 6, Deadlines = new Dictionary<string, long>(),
                RulesVersion = definition.RewardVersion
            };
            var current = Definition();
            string previous = Selection.Replace("courses_core_v1,", "courses_core_v1,golfie_courses_other_v1,");
            current.Version = previous.Replace(changed + "_v1", changed + "_v2");
            var data = new PlayerData(new Dictionary<string, object> { [SaveKeys.Offline.Name] = permit });
            var request = Claims(permit.Id, previous, 1);
            var response = EconomyBatch.Apply(data, new EconomyRules(current), request, "hash", Now, "assigned", "hash");
            Assert.That(response.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(response.Results.Single().Status, Is.EqualTo(eligible ? CommandStatus.Applied : CommandStatus.Rejected));
            Assert.That(data.Load(SaveKeys.Coins), Is.EqualTo(eligible ? 30 : 0));
            Assert.That(data.Load(SaveKeys.Experience), Is.EqualTo(eligible ? 120 : 0));
            Assert.That(data.Load(SaveKeys.TotalStars), Is.EqualTo(eligible ? 3 : 0));
            Assert.That(data.Changes.ContainsKey(LeaderboardIds.Xp), Is.EqualTo(eligible));
            Assert.That(data.Changes.ContainsKey(LeaderboardIds.Stars), Is.EqualTo(eligible));
            Assert.That(data.LoadRecord(SaveKeys.Offline).NextSlot, Is.EqualTo(1));
            Assert.That(EconomyBatch.Apply(data, new EconomyRules(current), request, "hash", Now, "", "").Status,
                Is.EqualTo(CommandStatus.Rejected));
        }

        [Test]
        public void SkippedLastSlotCannotStageAnyPreviousWin()
        {
            var rules = new EconomyRules(Definition());
            var permit = new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), EligibleCourses = new[] { "1" },
                ExpiresAt = Now + 60, Capacity = 6, RulesVersion = rules.Definition.RewardVersion
            };
            var data = new PlayerData(new Dictionary<string, object> { [SaveKeys.Offline.Name] = permit });
            var claims = Claims(permit.Id, Selection, 2);
            claims.Commands[1].OfflineSlot++;
            Assert.That(EconomyBatch.Apply(data, rules, claims, "hash", Now, "", "").Reason, Is.EqualTo("offline_claim_invalid"));
            Assert.That(permit.NextSlot, Is.Zero);
            Assert.That(data.Changes, Is.Empty);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AnExpiredEventBlocksClaimsAtIssueOrReconnection(bool issuedWithDeadline)
        {
            var definition = Definition();
            var data = new PlayerData(new());
            SessionRewards.Open(data, definition, new SessionInfo
            {
                ServerUnixTime = Now, Deadlines = issuedWithDeadline
                    ? new Dictionary<string, long> { ["wins"] = Now + 5 } : new Dictionary<string, long>()
            });
            var permit = data.LoadRecord(SaveKeys.Offline);
            var claims = Claims(permit.Id, Selection, EconomyLimits.OfflineClaims);
            Assert.That(EconomyBatch.Classify(claims), Is.EqualTo(CommandAuthority.OfflinePermit));
            var current = new Dictionary<string, long>();
            if (!issuedWithDeadline) current.Add("courses_core", Now + 5);
            var receipt = EconomyBatch.Apply(data, new EconomyRules(definition), claims, "hash", Now + 5, "", "", current);
            Assert.That(receipt.Results.All(result => result.Reason == "rules_changed"), Is.True);
            Assert.That(data.LoadRecord(SaveKeys.Offline).NextSlot, Is.EqualTo(6));
            Assert.That(data.Load(SaveKeys.Coins), Is.EqualTo(50));
        }

        [Test]
        public void DesignerAbilityUsesItsConfiguredPriceAndLimit()
        {
            var data = new PlayerData(new());
            data.Set(SaveKeys.Coins, 11);
            var definition = Definition();
            definition.Abilities = new[] { new AbilityDefinition { Id = "wave", CoinsPrice = 7, MaxUsesPerAttempt = 1 } };
            var attempt = new AttemptData();
            var command = new GameCommand { AbilityId = "wave" };
            Assert.That(RoundRules.UseAbility(data, definition, command, attempt, Now).CoinsDelta, Is.EqualTo(-7));
            Assert.That(RoundRules.UseAbility(data, definition, command, attempt, Now).Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(data.Load(SaveKeys.Coins), Is.EqualTo(4));
        }

        private static ExecuteBatchRequest Claims(string permitId, string version, int count) => new()
        {
            BatchId = Guid.NewGuid().ToString("N"),
            Commands = Enumerable.Range(0, count).Select(slot => new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.OfflineWin,
                CourseId = "1", AttemptId = permitId, OfflineSlot = slot, RulesVersion = version, RemainingMoves = 3
            }).ToArray()
        };

        internal static EconomyDefinition Definition() => new()
        {
            Version = Selection,
            Progression = new ProgressionDefinition { InitialRequirement = 100, Growth = 50, MaximumRequirement = 800,
                Ranks = new[] { new RankDefinition { Id = "beginner", Title = "beginner", BadgeColor = new RgbaColor { R = 1, G = 1, B = 1, A = 1 }, MinimumLevel = 1 },
                    new RankDefinition { Id = "amateur", Title = "amateur", BadgeColor = new RgbaColor { R = 1, G = 1, B = 1, A = 1 }, MinimumLevel = 6 } } },
            CourseCatalogs = new[] { new CourseCatalogDefinition { Id = "core", Courses = new[] {
                new CourseDefinition { Id = "1", Approved = true, MoveLimit = 6,
                    TwoStarMoves = 1, ThreeStarMoves = 3, CoinPickups = 5, StickerBits = 1 } } } },
            Wins = new WinDefinition { XpCompletion = 40, XpAdditionalStar = 20, XpFirstCompletion = 40,
                XpNewSticker = 20, CoinsByStars = new[] { 10, 20, 30 }, CoinsPerPickup = 1,
                StickerSlots = 10, StickersPerPage = 2, DiamondsPerPage = 1 },
            DailyGifts = new[] { new RewardDefinition { Coins = 50, Diamonds = 1 } },
            Abilities = new[] { new AbilityDefinition { Id = "magnet", Effect = AbilityEffect.Magnet, CoinsPrice = 10, WeeklyFreeUses = 1, MaxUsesPerAttempt = 1 },
                new AbilityDefinition { Id = "undo", Effect = AbilityEffect.Undo, CoinsPrice = 10, WeeklyFreeUses = 1 } },
            Continue = new ContinueDefinition { ExtraMoves = 3, DiamondPrices = new[] { 1, 2 } },
            Club = new ClubDefinition { PortalTier = 1, WindFieldTier = 2, GoldTier = 2,
                Tiers = new[] { new ClubTierDefinition { LengthMultiplier = 1 },
                    new ClubTierDefinition { CoinsPrice = 100, LengthMultiplier = 2, Bounces = 1 },
                    new ClubTierDefinition { CoinsPrice = 200, LengthMultiplier = 3, Bounces = 2 } } },
            ShopCatalogs = new[] { new ShopCatalogDefinition { Id = "core", Items = new[] { new ItemDefinition { USku = Sku, Grants = new[] {
                new GrantDefinition { Key = SaveKeys.ItemCount(Sku).Name, Amount = 1, Limit = 1 } } } }, Offers = new[] { new OfferDefinition { CatalogListingId = "green_skin", USku = Sku,
                Kind = PurchaseKind.Wallet, CoinsPrice = 10, DiamondsPrice = 1 } } } }
        };
    }
}
