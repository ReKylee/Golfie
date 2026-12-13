using System;
using System.Collections;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Services;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public sealed class EconomyServiceTests : GameSceneFixture
    {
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
            Assert.That(economy.RoundRules(attempt).Courses[first.Id], Is.SameAs(first));
            Assert.That(courses[0], Is.Not.SameAs(first));
            var result = economy.CompleteAsync(first.MoveLimit - 1, 0, 0);
            yield return result;
            Assert.That(Save.LastCommand.AttemptId, Is.EqualTo(attempt.Id));
            Assert.That(Save.LastCommand.RulesVersion, Is.EqualTo(accepted.Version));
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
