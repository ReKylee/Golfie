using System;
using System.Collections;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Services;
using Golfie.UI;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public sealed class EconomyServiceTests : GameSceneFixture
    {
        [Test]
        public void EarlierEventKeepsTheBundledHomeAndItsExpiredOverrideAllowsOnlyPractice()
        {
            var bundled = ShippedConfig;
            var home = bundled.CourseCatalogs[0];
            var eventArea = new CourseCatalogDefinition
            {
                Id = "bonus", MapPrefabAddress = home.MapPrefabAddress,
                Courses = new[] { new CourseDefinition { Id = "bonus_01" } }
            };
            var replacement = new CourseCatalogDefinition { Id = home.Id, Courses = home.Courses };
            using var save = new SnapshotSave(new EconomyDefinition { CourseCatalogs = new[] { eventArea, replacement } });
            save.Session.Deadlines = new() { ["courses_" + home.Id] = save.EstimatedServerUnixTime };
            using var economy = new EconomyService(bundled, save);
            var courses = economy.Courses;
            Assert.That(courses.Area, Is.SameAs(home));
            Assert.That(economy.ShouldPractice(courses[0]), Is.True);
            economy.SwitchArea();
            Assert.That(courses.Area, Is.SameAs(eventArea));
            Assert.That(courses.IndexOf(home.Courses[0].Id), Is.EqualTo(-1));
            economy.SwitchArea();
            Assert.That(courses.Area, Is.SameAs(home));
            Assert.That(courses.IndexOf(home.Courses[0].Id), Is.Zero);
        }

        [UnityTest]
        public IEnumerator FinishingAnExistingAttemptUsesTheAcceptedCourses()
        {
            var accepted = ShippedConfig;
            var courses = Configure(accepted);
            var first = courses[0];
            var attempt = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = first.Id, RulesVersion = accepted.Version
            };
            Save.AssignAttempt(attempt);
            var updated = ShippedConfig;
            updated.Version = accepted.Version.Replace("golfie_courses_core_v", "golfie_courses_core_v1");
            Save.Assign(updated);
            Save.Session.RetainedDefinitions = new[] { accepted };

            var economy = ServiceProvider.Economy;
            Assert.That(economy.RoundRules(attempt).Courses[first.Id].Course, Is.SameAs(first));
            Assert.That(courses[0], Is.Not.SameAs(first));
            var result = economy.CompleteAsync(first.MoveLimit - 1, 0, 0);
            yield return result;
            Assert.That(Save.LastCommand.AttemptId, Is.EqualTo(attempt.Id));
            Assert.That(Save.LastCommand.RulesVersion, Is.EqualTo(accepted.Version));
        }

        [Test]
        public void ExpiringTheNextAreaKeepsTheCurrentMapAndSkipsClosedNeighbors()
        {
            var courses = Configure(ShippedConfig);
            var home = courses.Area;
            var bonus = new CourseCatalogDefinition { Id = "bonus" };
            var summer = new CourseCatalogDefinition { Id = "summer" };
            var assignment = new EconomyDefinition { CourseCatalogs = new[] { bonus, home, summer } };
            long now = Save.EstimatedServerUnixTime;
            Save.Assign(assignment, new() { ["courses_summer"] = now + 30, ["courses_bonus"] = now + 60 });
            int refreshes = 0;
            courses.AreaChanged += () => refreshes++;

            Assert.That(courses.NextArea, Is.SameAs(summer));
            Assert.That(PlayerEconomy.NextContentBoundary(now), Is.EqualTo(now + 30));
            Save.AdvanceTime(30);
            Assert.That(courses.NextArea, Is.SameAs(bonus));
            Assert.That(refreshes, Is.Zero);

            PlayerEconomy.SwitchArea();
            Assert.That(courses.Area, Is.SameAs(bonus));
            Assert.That(courses.NextArea, Is.SameAs(home));
            Assert.That(refreshes, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ExhaustedPermitLeavesPracticeOpenAcrossReconnection()
        {
            var courses = Configure(ShippedConfig);
            var economy = ServiceProvider.Economy;
            Save.SetOnline(false);
            economy.PracticingRound = economy.ShouldPractice(courses[0]);
            Assert.That(economy.PracticingRound, Is.True);
            Save.SetOnline(true);
            var result = economy.BeginAsync(courses[0].Id);
            yield return result;
            Assert.That(result.Result.Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(Save.LastCommand, Is.Null);
        }

        [UnityTest]
        public IEnumerator CorrectingTheClockRearmsTheSameOverrideDeadline()
        {
            Configure(ShippedConfig);
            Save.SetOnline(false);
            Save.AdvanceTime(43200 - Save.EstimatedServerUnixTime % 86400);
            Save.Session.AssignmentEndsAt = Save.EstimatedServerUnixTime + 120;
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var host = UnityEngine.Object.FindAnyObjectByType<HomeScreen>();
            using var schedule = new SessionSchedule(host, Save, PlayerEconomy);
            int refreshes = 0;
            schedule.RefreshRequested += () => refreshes++;
            schedule.Arm();

            Save.AdvanceTime(120);
            Save.SetOnline(true);
            schedule.Arm();
            yield return null;
            yield return null;
            Assert.That(refreshes, Is.EqualTo(1));
            schedule.Arm();
            Assert.That(schedule.RefreshDue, Is.False, "The expired assignment should only fire once");

            Save.AdvanceTime(-120);
            schedule.Arm();
            Save.AdvanceTime(120);
            Assert.That(schedule.RefreshDue, Is.True, "An early expiry must not suppress the real deadline");
        }

        [UnityTest]
        public IEnumerator AnExpiredDiscountClosesTheOfferWithoutDisablingCourseRewards()
        {
            var courses = Configure(ShippedConfig);
            var economy = ServiceProvider.Economy;
            var catalog = economy.Definition.ShopCatalogs[0];
            var offer = catalog.Offers[0];
            Save.Session.Deadlines = new Dictionary<string, long>
            {
                ["shop_" + catalog.Id] = Save.EstimatedServerUnixTime + 60
            };
            Assert.That(economy.Shop.Availability(offer), Is.Not.EqualTo(OfferAvailability.Closed));
            Save.AdvanceTime(60);
            Assert.That(economy.Shop.Availability(offer), Is.EqualTo(OfferAvailability.Closed));
            Assert.That(economy.ShouldPractice(courses[0]), Is.False);
            yield return null;
        }
    }
}
