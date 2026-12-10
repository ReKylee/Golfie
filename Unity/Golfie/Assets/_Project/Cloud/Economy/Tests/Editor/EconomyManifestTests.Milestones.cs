#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    public sealed partial class EconomyManifestTests
    {
        [TestCase(12)]
        [TestCase(13)]
        public void ManualScorecardFixturesUseTheApprovedDevelopmentCourseCatalog(int version)
        {
            var production = ReadNativeDefinition(11).Definition;
            var fixture = ReadNativeDefinition(version).Definition;
            var productionIndex = new EconomyIndex(production);
            var index = new EconomyIndex(fixture);

            Assert.That(productionIndex.Courses, Has.Count.EqualTo(6));
            Assert.That(productionIndex.Courses.Values.All(course => !course.Approved), Is.True);
            Assert.That(index.Courses.Values.Where(course => course.Approved).Select(course => course.Id),
                Is.EqualTo(new[] { "core_01" }));
            Assert.That(index.Courses["core_01"].MoveLimit, Is.EqualTo(6));
            Assert.That(fixture.Manifest.CourseCatalogs, Is.EqualTo(new[] { "golfie_courses_core_v2" }));
            Assert.That(production.Manifest.CourseCatalogs, Is.EqualTo(new[] { "golfie_courses_core_v1" }));
            Assert.That(fixture.Manifest.Resources().Where(resource => resource.Type != typeof(CourseCatalogDefinition) &&
                    resource.Type != typeof(WinDefinition)).Select(resource => resource.Key),
                Is.EquivalentTo(production.Manifest.Resources().Where(resource => resource.Type != typeof(CourseCatalogDefinition) &&
                    resource.Type != typeof(WinDefinition)).Select(resource => resource.Key)));
        }

        [Test]
        public void DevelopmentDraftPreservesTheUserApprovalAndTheProductionBaseline()
        {
            var published = ReadNativeDefinition(11).Definition;
            var draft = ReadNativeDefinition(12).Definition;
            var originalCourse = new EconomyIndex(published).Courses["core_01"];
            var draftCourse = new EconomyIndex(draft).Courses["core_01"];

            Assert.That(originalCourse.Approved, Is.False);
            Assert.That(draftCourse.Approved, Is.True);
            Assert.That(draft.Manifest.CourseCatalogs, Is.EqualTo(new[] { "golfie_courses_core_v2" }));
            Assert.That(draft.Manifest.Resources().Select(resource => resource.Key),
                Is.EquivalentTo(published.Manifest.Resources().Select(resource =>
                    resource.Key == "golfie_courses_core_v1" ? "golfie_courses_core_v2" : resource.Key)));
            Assert.That((draftCourse.Id, draftCourse.PreviousId, draftCourse.MoveLimit,
                    draftCourse.TwoStarMoves, draftCourse.ThreeStarMoves, draftCourse.CoinPickups, draftCourse.StickerBits),
                Is.EqualTo((originalCourse.Id, originalCourse.PreviousId, originalCourse.MoveLimit,
                    originalCourse.TwoStarMoves, originalCourse.ThreeStarMoves, originalCourse.CoinPickups, originalCourse.StickerBits)));
        }

        [Test]
        public void ManualScorecardVariantsChangeOnlyTheCoinPayoutCurve()
        {
            var control = ReadNativeDefinition(12).Definition;
            var variant = ReadNativeDefinition(13).Definition;

            Assert.That(control.Manifest.Resources().Where(resource => resource.Type != typeof(WinDefinition)),
                Is.EquivalentTo(variant.Manifest.Resources().Where(resource => resource.Type != typeof(WinDefinition))));
            Assert.That(control.Wins.CoinsByStars, Is.EqualTo(new[] { 50, 100, 150 }));
            Assert.That(variant.Wins.CoinsByStars, Is.EqualTo(new[] { 60, 120, 180 }));
            Assert.That(variant.Wins.CoinsPerPickup, Is.EqualTo(control.Wins.CoinsPerPickup));
            Assert.That(variant.Wins.XpCompletion, Is.EqualTo(control.Wins.XpCompletion));
            Assert.That(variant.Wins.XpAdditionalStar, Is.EqualTo(control.Wins.XpAdditionalStar));
            Assert.That(variant.Wins.XpFirstCompletion, Is.EqualTo(control.Wins.XpFirstCompletion));
            Assert.That(variant.Wins.XpNewSticker, Is.EqualTo(control.Wins.XpNewSticker));
            Assert.That(variant.Wins.StickerSlots, Is.EqualTo(control.Wins.StickerSlots));
            Assert.That(variant.Wins.StickersPerPage, Is.EqualTo(control.Wins.StickersPerPage));
            Assert.That(variant.Wins.DiamondsPerPage, Is.EqualTo(control.Wins.DiamondsPerPage));
        }

        [TestCase(12, 165, 215)]
        [TestCase(13, 195, 275)]
        public void ManualScorecardUsesNormalWinUpgradeOfflineAndReplayRules(int version, int wonCoins, int finalCoins)
        {
            const long now = 1_800_000_000;
            var rules = new EconomyRules(ReadNativeDefinition(version).Definition);
            var otherAssignment = new EconomyRules(ReadNativeDefinition(version == 12 ? 13 : 12).Definition);
            var stored = new Dictionary<string, object>(StringComparer.Ordinal);
            var begin = Request(CommandKind.Begin);
            begin.Commands[0].CourseId = "core_01";
            var begun = Apply(begin);
            Assert.That(begun.Attempt.RulesVersion, Is.EqualTo(version));

            var win = Request(CommandKind.Win);
            win.Commands[0].CourseId = "core_01";
            win.Commands[0].AttemptId = begun.Attempt.Id;
            win.Commands[0].RemainingMoves = 3;
            win.Commands[0].CoinPickups = 3;
            var mismatchedState = new PlayerData(stored);
            Assert.That(otherAssignment.Evaluate(mismatchedState, win, "wrong-rules", now).Status,
                Is.EqualTo(CommandStatus.RulesChanged));
            Assert.That(mismatchedState.Changes, Is.Empty);

            var won = Apply(win);
            Assert.That(won.Results[0].CoinsDelta, Is.EqualTo(wonCoins));
            Assert.That(won.Results[0].Xp, Is.EqualTo(120));
            Assert.That(won.Results[0].FirstClear, Is.True);
            Assert.That(won.Attempt, Is.Null);

            var upgrade = Request(CommandKind.Upgrade);
            upgrade.Commands[0].Tier = 1;
            var upgraded = Apply(upgrade);
            Assert.That(upgraded.Results[0].CoinsDelta, Is.EqualTo(-100));
            Assert.That(new PlayerData(stored).Load(SaveKeys.ClubTier), Is.EqualTo(1));
            Assert.That(Apply(win), Is.SameAs(won), "An uncertain win retry must return its original receipt.");
            Assert.That(new PlayerData(stored).Load(SaveKeys.Coins), Is.EqualTo(wonCoins - 100));
            Assert.That(new PlayerData(stored).Load(SaveKeys.Revision), Is.EqualTo(3));

            var stale = Request(CommandKind.Upgrade);
            stale.ExpectedRevision = 1;
            stale.Commands[0].Tier = 2;
            var staleState = new PlayerData(stored);
            Assert.That(rules.Evaluate(staleState, stale, "stale-client", now).Status,
                Is.EqualTo(CommandStatus.Conflict));
            Assert.That(staleState.Changes, Is.Empty);

            var prepared = Apply(Request(CommandKind.PrepareOffline));
            var offline = Request(CommandKind.OfflineWin);
            offline.Commands[0].CourseId = "core_01";
            offline.Commands[0].AttemptId = prepared.Offline.Id;
            offline.Commands[0].RemainingMoves = 3;
            var synced = Apply(offline);
            Assert.That(synced.Offline.NextSlot, Is.EqualTo(1));
            Assert.That(synced.Results[0].FirstClear, Is.False);
            Assert.That(synced.AssignmentId, Is.EqualTo("manual-fixture-" + version));
            Assert.That(new PlayerData(stored).Load(SaveKeys.Coins), Is.EqualTo(finalCoins));
            Assert.That(new PlayerData(stored).Load(SaveKeys.Experience), Is.EqualTo(200));

            var duplicateSlot = Request(CommandKind.OfflineWin);
            duplicateSlot.Commands[0] = offline.Commands[0];
            var duplicateState = new PlayerData(stored);
            Assert.That(rules.Evaluate(duplicateState, duplicateSlot, "another-batch", now).Reason,
                Is.EqualTo("offline_claim_invalid"));
            Assert.That(duplicateState.Changes, Is.Empty);

            ExecuteBatchRequest Request(CommandKind kind) => new()
            {
                BatchId = Guid.NewGuid().ToString("N"),
                ExpectedRevision = new PlayerData(stored).Load(SaveKeys.Revision),
                Commands = new[] { new GameCommand { Id = Guid.NewGuid().ToString("N"), Kind = kind, RulesVersion = version } }
            };

            BatchResult Apply(ExecuteBatchRequest request)
            {
                var data = new PlayerData(stored);
                var result = rules.Evaluate(data, request, RequestFingerprint.Batch("development/manual-fixture", request),
                    now, "manual-fixture-" + version, "manual-fixture-hash-" + version);
                Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied), result.Reason);
                Assert.That(data.Changes.Count, Is.LessThanOrEqualTo(EconomyLimits.AtomicKeys));
                foreach (var change in data.Changes) stored[change.Key] = change.Value;
                return result;
            }
        }
    }
}
