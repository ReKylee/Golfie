#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class EconomyRulesTests
    {
        private const long Now = 1_800_000_000;
        private const string Sku = "com.theclub.golfie.skin.green";

        [TestCase(SaleKind.Always, long.MaxValue)]
        [TestCase(SaleKind.Closed, 0L)]
        public void AlwaysAndClosedSalesIgnoreStartAndDuration(SaleKind kind, long expected)
        {
            var window = new SaleDefinition { Kind = kind };

            Assert.That(window.ExpiresAt(Now), Is.EqualTo(expected));
        }

        [TestCase(SaleKind.Scheduled, -1, 0L)]
        [TestCase(SaleKind.Scheduled, 0, Now + 60)]
        [TestCase(SaleKind.Scheduled, 59, Now + 60)]
        [TestCase(SaleKind.Scheduled, 60, 0L)]
        [TestCase(SaleKind.FirstWin, -1, 0L)]
        [TestCase(SaleKind.FirstWin, 0, Now + 60)]
        [TestCase(SaleKind.FirstWin, 59, Now + 60)]
        [TestCase(SaleKind.FirstWin, 60, 0L)]
        public void TimedSalesIncludeTheirStartAndExcludeTheirExpiry(SaleKind kind, int elapsed, long expected)
        {
            var window = new SaleDefinition
            {
                Kind = kind, StartsAt = kind == SaleKind.Scheduled ? Now : Now - 100, DurationSeconds = 60
            };

            Assert.That(window.ExpiresAt(Now + elapsed, kind == SaleKind.FirstWin ? Now : Now - 100), Is.EqualTo(expected));
        }

        [TestCase(SaleKind.Scheduled)]
        [TestCase(SaleKind.FirstWin)]
        public void UnstartedSalesRemainClosed(SaleKind kind)
        {
            var window = new SaleDefinition
            {
                Kind = kind, StartsAt = kind == SaleKind.Scheduled ? 0 : Now, DurationSeconds = long.MaxValue
            };

            Assert.That(window.ExpiresAt(Now), Is.Zero);
        }

        [Test]
        public void SaleExpiryCannotOverflow()
        {
            var window = new SaleDefinition { Kind = SaleKind.Scheduled, StartsAt = long.MaxValue - 5, DurationSeconds = 10 };

            Assert.Throws<OverflowException>(() => window.ExpiresAt(window.StartsAt));
        }

        [TestCase(SaleKind.Scheduled, false)]
        [TestCase(SaleKind.Scheduled, true)]
        [TestCase(SaleKind.FirstWin, false)]
        [TestCase(SaleKind.FirstWin, true)]
        public void PublishedSaleWindowsAcceptTheLastRepresentableExpiryAndRejectTheNextSecond(
            SaleKind kind, bool catalogWindow)
        {
            var definition = Definition();
            long latestStart = kind == SaleKind.Scheduled ? Now : SaveKeys.FirstWinEpoch.ToUnixTimeSeconds() + int.MaxValue;
            var window = new SaleDefinition
            {
                Kind = kind, StartsAt = kind == SaleKind.Scheduled ? latestStart : 0,
                FirstWinCourseId = "1", DurationSeconds = long.MaxValue - latestStart
            };
            if (catalogWindow) definition.Catalogs[0].Window = window;
            else definition.Catalogs[0].Offers[0].Window = window;

            Assert.DoesNotThrow(() => new EconomyIndex(definition));
            Assert.That(window.ExpiresAt(latestStart, latestStart), Is.EqualTo(long.MaxValue));

            window.DurationSeconds++;

            Assert.Throws<ArgumentException>(() => new EconomyIndex(definition),
                "Published tuning must reject an expiry beyond the timestamp range.");
        }

        [TestCase(SaleKind.Always, false)]
        [TestCase(SaleKind.Always, true)]
        [TestCase(SaleKind.Closed, false)]
        [TestCase(SaleKind.Closed, true)]
        public void UntimedSaleWindowsDoNotValidateUnusedExpiryFields(SaleKind kind, bool catalogWindow)
        {
            var definition = Definition();
            var window = new SaleDefinition { Kind = kind, StartsAt = long.MaxValue, DurationSeconds = long.MaxValue };
            if (catalogWindow) definition.Catalogs[0].Window = window;
            else definition.Catalogs[0].Offers[0].Window = window;

            Assert.DoesNotThrow(() => new EconomyIndex(definition));
            Assert.That(window.ExpiresAt(Now), Is.EqualTo(kind == SaleKind.Always ? long.MaxValue : 0));
        }

        [Test]
        public void DuplicateBatchReplaysReceiptAfterOtherRevisions()
        {
            var rules = new EconomyRules(Definition());
            var request = Request(CommandKind.DailyGift);
            var data = new PlayerData();
            var first = rules.Evaluate(data, request, "same", Now);
            var saved = new PlayerData(data.Changes);
            saved.Set(SaveKeys.Revision, 9L);
            var replay = rules.Evaluate(saved, request, "same", Now + 1);
            Assert.That(replay, Is.SameAs(first));
            Assert.That(saved.Load(SaveKeys.Coins), Is.EqualTo(50));
            Assert.That(saved.Load(SaveKeys.Revision), Is.EqualTo(9));
        }

        [Test]
        public void ReusingBatchIdWithDifferentPayloadIsRejected()
        {
            var rules = new EconomyRules(Definition());
            var request = Request(CommandKind.DailyGift);
            var data = new PlayerData();
            rules.Evaluate(data, request, "one", Now);
            Assert.That(rules.Evaluate(new PlayerData(data.Changes), request, "two", Now).Reason,
                Is.EqualTo("request_id_reused"));
        }

        [Test]
        public void StaleRevisionDoesNotStageWrites()
        {
            var data = new PlayerData(new Dictionary<string, object> { [SaveKeys.Revision.Name] = 4L });
            var response = new EconomyRules(Definition()).Evaluate(data, Request(CommandKind.DailyGift), "hash", Now);
            Assert.That(response.Status, Is.EqualTo(CommandStatus.Conflict));
            Assert.That(data.Changes, Is.Empty);
        }

        [Test]
        public void InvalidLaterCommandRejectsWholeBatch()
        {
            var request = Request(CommandKind.DailyGift);
            request.Commands = new[] { request.Commands[0], new GameCommand { Id = Guid.NewGuid().ToString("N"),
                Kind = CommandKind.Upgrade, RulesVersion = 1, Tier = 99 } };
            var result = new EconomyRules(Definition()).Evaluate(new PlayerData(), request, "hash", Now);
            Assert.That(result.Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(result.Results, Is.Empty);
            Assert.That(result.Changes, Is.Empty);
        }

        [Test]
        public void MixedCurrencyPriceRequiresBothBalances()
        {
            var request = Request(CommandKind.Buy);
            request.Commands[0].CatalogListingId = "green_skin";
            request.Commands[0].USku = Sku;
            var data = new PlayerData(new Dictionary<string, object> {
                [SaveKeys.Coins.Name] = 100, [SaveKeys.Diamonds.Name] = 0 });
            var result = new EconomyRules(Definition()).Evaluate(data, request, "hash", Now);
            Assert.That(result.Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(result.Changes, Is.Empty);
        }

        [Test]
        public void OfflineClaimsAreOrderedSingleUseAndKeepAssignment()
        {
            var permit = Permit();
            var data = new PlayerData(new Dictionary<string, object> { [SaveKeys.Offline.Name] = permit });
            var request = Request(CommandKind.OfflineWin);
            request.Commands[0].AttemptId = permit.Id;
            request.Commands[0].CourseId = "1";
            request.Commands[0].RemainingMoves = 3;
            var rules = new EconomyRules(Definition());
            var result = rules.Evaluate(data, request, "hash", Now, "original-assignment", "original-hash");
            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(result.Offline.NextSlot, Is.EqualTo(1));
            Assert.That(result.AssignmentId, Is.EqualTo("original-assignment"));
            Assert.That(result.Results[0].Xp, Is.EqualTo(120));
            var replay = Request(CommandKind.OfflineWin);
            replay.ExpectedRevision = 1;
            replay.Commands[0] = request.Commands[0];
            Assert.That(rules.Evaluate(new PlayerData(data.Changes), replay, "newhash", Now).Reason,
                Is.EqualTo("offline_claim_invalid"));
        }

        [Test]
        public void ExpiredOfflinePermitCannotGrant()
        {
            var permit = Permit();
            permit.ExpiresAt = Now;
            var request = Request(CommandKind.OfflineWin);
            request.Commands[0].AttemptId = permit.Id;
            request.Commands[0].CourseId = "1";
            Assert.That(new EconomyRules(Definition()).Evaluate(new PlayerData(new Dictionary<string, object>
                { [SaveKeys.Offline.Name] = permit }), request, "hash", Now).Status, Is.EqualTo(CommandStatus.Rejected));
        }

        [Test]
        public void FourOfflineFirstWinsFitOneAtomicCommit()
        {
            var definition = Definition();
            definition.CourseCatalogs[0].Courses = Enumerable.Range(1, 4).Select(id => new CourseDefinition
            { Id = id.ToString(CultureInfo.InvariantCulture), PreviousId = id == 1 ? null : (id - 1).ToString(CultureInfo.InvariantCulture), Approved = true, MoveLimit = 6, TwoStarMoves = 1, ThreeStarMoves = 3,
                CoinPickups = 5, StickerBits = 1 << (id - 1) }).ToArray();
            var permit = Permit();
            var request = Request(CommandKind.OfflineWin);
            request.Commands = Enumerable.Range(0, 4).Select(slot => new GameCommand {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.OfflineWin, RulesVersion = 1,
                AttemptId = permit.Id, OfflineSlot = slot, CourseId = (slot + 1).ToString(CultureInfo.InvariantCulture),
                RemainingMoves = 3, CoinPickups = 5, StickerBits = 1 << slot }).ToArray();
            var data = new PlayerData(new Dictionary<string, object> { [SaveKeys.Offline.Name] = permit });
            var result = new EconomyRules(definition).Evaluate(data, request, "hash", Now);
            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(data.Changes.Count, Is.LessThanOrEqualTo(EconomyLimits.AtomicKeys));
            Assert.That(result.Results, Has.Length.EqualTo(4));
            Assert.That(result.Offline.NextSlot, Is.EqualTo(4));
        }

        [Test]
        public void AggregateChangesCannotOverflowCloudSaveAtomicLimit()
        {
            var definition = Definition();
            SetInventoryBundle(definition, 16);
            var request = Request(CommandKind.Buy);
            request.Commands[0].CatalogListingId = "green_skin";
            request.Commands[0].USku = Sku;
            request.Commands = new[] { request.Commands[0], new GameCommand { Id = Guid.NewGuid().ToString("N"),
                Kind = CommandKind.DailyGift, RulesVersion = 1 } };
            var data = new PlayerData(new Dictionary<string, object> { [SaveKeys.Coins.Name] = 100,
                [SaveKeys.Diamonds.Name] = 20 });
            Assert.That(new EconomyRules(definition).Evaluate(data, request, "hash", Now).Reason, Is.EqualTo("batch_too_large"));
        }

        [Test]
        public void ImpossibleScoreAndUnapprovedCourseAreRejected()
        {
            var definition = Definition();
            var request = Request(CommandKind.Begin);
            request.Commands[0].CourseId = "1";
            definition.CourseCatalogs[0].Courses[0].Approved = false;
            Assert.That(new EconomyRules(definition).Evaluate(new PlayerData(), request, "hash", Now).Reason,
                Is.EqualTo("course_unavailable"));
            definition.CourseCatalogs[0].Courses[0].Approved = true;
            var permit = Permit();
            request = Request(CommandKind.OfflineWin);
            request.Commands[0].CourseId = "1";
            request.Commands[0].AttemptId = permit.Id;
            request.Commands[0].RemainingMoves = definition.CourseCatalogs[0].Courses[0].MoveLimit;
            Assert.That(new EconomyRules(definition).Evaluate(new PlayerData(new Dictionary<string, object>
                { [SaveKeys.Offline.Name] = permit }), request, "hash", Now).Reason, Is.EqualTo("score_invalid"));
        }

        [Test]
        public void NumericOverflowRejectsInsteadOfWrappingBalance()
        {
            var data = new PlayerData(new Dictionary<string, object> { [SaveKeys.Coins.Name] = int.MaxValue });
            Assert.That(new EconomyRules(Definition()).Evaluate(data, Request(CommandKind.DailyGift), "hash", Now).Reason,
                Is.EqualTo("amount_overflow"));
        }

        [Test]
        public void FingerprintBindsAccountRevisionAndCommand()
        {
            var request = Request(CommandKind.DailyGift);
            string original = RequestFingerprint.Batch("project/environment/player", request);
            Assert.That(RequestFingerprint.Batch("project/environment/another", request), Is.Not.EqualTo(original));
            request.ExpectedRevision++;
            Assert.That(RequestFingerprint.Batch("project/environment/player", request), Is.Not.EqualTo(original));
        }

        [Test]
        public void FiveCommandsAndDuplicateCommandIdsFailBoundaryValidation()
        {
            var request = Request(CommandKind.DailyGift);
            request.Commands = Enumerable.Repeat(request.Commands[0], 5).ToArray();
            Assert.That(EconomyRules.Valid(request), Is.False);
            request.Commands = request.Commands.Take(2).ToArray();
            Assert.That(EconomyRules.Valid(request), Is.False);
        }

        [TestCase("duplicate_id")]
        [TestCase("null_command")]
        [TestCase("unknown_kind")]
        [TestCase("invalid_rules")]
        [TestCase("invalid_ability")]
        [TestCase("long_attempt")]
        [TestCase("long_listing")]
        [TestCase("long_sku")]
        public void TheLastCommandMustPassTheSameBoundaryChecksAsTheFirst(string invalid)
        {
            var request = Request(CommandKind.DailyGift);
            request.Commands = Enumerable.Range(0, EconomyLimits.BatchCommands).Select(_ => new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.DailyGift, RulesVersion = 1
            }).ToArray();
            Assert.That(EconomyRules.Valid(request), Is.True);
            var last = request.Commands[request.Commands.Length - 1];
            switch (invalid)
            {
                case "duplicate_id": last.Id = request.Commands[0].Id; break;
                case "null_command": request.Commands[request.Commands.Length - 1] = null!; break;
                case "unknown_kind": last.Kind = (CommandKind)int.MaxValue; break;
                case "invalid_rules": last.RulesVersion = 0; break;
                case "invalid_ability": last.Kind = CommandKind.UseAbility; last.CourseId = "1"; break;
                case "long_attempt": last.AttemptId = new string('a', 33); break;
                case "long_listing": last.CatalogListingId = new string('a', 129); break;
                case "long_sku": last.USku = new string('a', 129); break;
            }

            Assert.That(EconomyRules.Valid(request), Is.False);
        }

        [TestCase(0, 50, 800)]
        [TestCase(100, 0, 800)]
        [TestCase(100, 50, 99)]
        public void InvalidProgressionCurveCannotBeUsed(int initial, int growth, int maximum)
        {
            var definition = Definition();
            definition.Progression = new ProgressionDefinition
            {
                InitialRequirement = initial, Growth = growth, MaximumRequirement = maximum
            };
            Assert.That(() => new EconomyRules(definition), Throws.TypeOf<ArgumentException>());
        }
        [TestCase(null)]
        [TestCase("")]
        [TestCase("../forest_1")]
        [TestCase("Forest_1")]
        public void RoundCommandsRejectMissingOrUnsafeStringCourseIds(string? id)
        {
            var request = Request(CommandKind.Begin);
            request.Commands[0].CourseId = id;
            Assert.That(EconomyRules.Valid(request), Is.False);
        }

        [Test]
        public void CommandsWithoutCoursesDoNotLookUpANullDictionaryKey()
        {
            var request = Request(CommandKind.DailyGift);
            Assert.That(EconomyRules.Valid(request), Is.True);
            Assert.That(new EconomyRules(Definition()).Keys(request.Commands).ToArray(),
                Has.None.StartsWith("course_"));
            request.Commands[0].CourseId = "forest_1";
            Assert.That(EconomyRules.Valid(request), Is.False);
        }

        [Test]
        public void NamedCourseIdsUseTheirOwnSaveKeysAndNormalWinRules()
        {
            var definition = Definition();
            definition.CourseCatalogs[0].Courses[0].Id = "forest_1";
            var rules = new EconomyRules(definition);
            var begin = Request(CommandKind.Begin);
            begin.Commands[0].CourseId = "forest_1";
            var data = new PlayerData();
            var begun = rules.Evaluate(data, begin, "begin", Now);
            Assert.That(begun.Status, Is.EqualTo(CommandStatus.Applied));

            var win = Request(CommandKind.Win);
            win.ExpectedRevision = begun.Revision;
            win.Commands[0].CourseId = "forest_1";
            win.Commands[0].AttemptId = begun.Attempt.Id;
            win.Commands[0].RemainingMoves = 3;
            var saved = new PlayerData(data.Changes);
            var won = rules.Evaluate(saved, win, "win", Now + 1);
            Assert.That(won.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(won.Results[0].CoinsDelta, Is.EqualTo(30));
            Assert.That(saved.Load(SaveKeys.BestStars("forest_1")), Is.EqualTo(3));
            Assert.That(saved.Load(SaveKeys.BestStars("forest_01")), Is.Zero);
            Assert.That(SaveKeys.BestStars("101").Name, Is.EqualTo("course_101_stars"));
        }

        private static ExecuteBatchRequest Request(CommandKind kind) => new()
        {
            BatchId = Guid.NewGuid().ToString("N"),
            Commands = new[] { new GameCommand { Id = Guid.NewGuid().ToString("N"), Kind = kind, RulesVersion = 1 } }
        };

        private static OfflinePermit Permit() => new()
        {
            Id = Guid.NewGuid().ToString("N"), RulesVersion = 1, Capacity = 6, ExpiresAt = Now + 100,
            AssignmentId = "original-assignment", ConfigAssignmentHash = "original-hash"
        };

        internal static void SetInventoryBundle(EconomyDefinition definition, int count)
        {
            var targets = Enumerable.Range(0, count).Select(index =>
            {
                string sku = "com.theclub.golfie.test." + index;
                return new ItemDefinition { USku = sku, Grants = new[] {
                    new GrantDefinition { Key = SaveKeys.ItemCount(sku).Name, Amount = 1, Limit = 1 } } };
            }).ToArray();
            var catalog = definition.Catalogs[0];
            catalog.Items[0].Grants = targets.Select(item => item.Grants[0]).ToArray();
            catalog.Items = catalog.Items.Concat(targets).ToArray();
        }

        internal static EconomyDefinition Definition() => new()
        {
            Version = 1,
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
            Abilities = new[] { new AbilityDefinition { Id = "undo", Effect = AbilityEffect.Undo, CoinsPrice = 10, WeeklyFreeUses = 1 },
                new AbilityDefinition { Id = "magnet", Effect = AbilityEffect.Magnet, CoinsPrice = 10, WeeklyFreeUses = 1, MaxUsesPerAttempt = 1 } },
            Continue = new ContinueDefinition { ExtraMoves = 3, DiamondPrices = new[] { 1, 2 } },
            Club = new ClubDefinition { PortalTier = 1, WindFieldTier = 2, GoldTier = 2,
                Tiers = new[] { new ClubTierDefinition { LengthMultiplier = 1 },
                    new ClubTierDefinition { CoinsPrice = 100, LengthMultiplier = 2, Bounces = 1 },
                    new ClubTierDefinition { CoinsPrice = 200, LengthMultiplier = 3, Bounces = 2 } } },
            Catalogs = new[] { new CatalogDefinition { Id = "core", Items = new[] { new ItemDefinition { USku = Sku, Grants = new[] {
                new GrantDefinition { Key = SaveKeys.ItemCount(Sku).Name, Amount = 1, Limit = 1 } } } }, Offers = new[] { new OfferDefinition { CatalogListingId = "green_skin", USku = Sku,
                Kind = PurchaseKind.Wallet, CoinsPrice = 10, DiamondsPrice = 1 } } } }
        };
    }
}
