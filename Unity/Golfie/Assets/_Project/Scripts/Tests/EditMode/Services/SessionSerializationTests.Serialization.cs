using System;
using Golfie.Contracts;
using Newtonsoft.Json;
using NUnit.Framework;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;

namespace Golfie.Save.Tests
{
    [Category("Integration")]
    public sealed class SessionSerializationTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void InstalledSdkGetAsPreservesNestedValueArrays(bool cloudCode)
        {
            var source = PlayerSaveTests.State().Session;
            source.RequiresIntegrity = false;
            source.Definition.DailyGifts[0].Diamonds = 3;
            source.Definition.Catalogs[0].Window = new SaleDefinition
                { Kind = SaleKind.Scheduled, StartsAt = 1000, DurationSeconds = 600 };
            source.Definition.Catalogs[0].Offers[0].Window = new SaleDefinition
                { Kind = SaleKind.FirstWin, FirstWinCourseId = "main_01", DurationSeconds = 120 };
            source.RetainedDefinitions = new[] { PlayerSave.Copy(source).Definition };

            // SDK response wrappers are internal. Use their actual JSON converter and GetAs implementation.
            var service = cloudCode ? typeof(CloudCodeService) : typeof(CloudSaveService);
            var wrapper = service.Assembly.GetType(service.Namespace + ".Internal.Http.JsonObject", throwOnError: true);
            var response = JsonConvert.DeserializeObject(JsonConvert.SerializeObject(source), wrapper);
            var getAs = wrapper.GetMethod("GetAs", Type.EmptyTypes).MakeGenericMethod(typeof(SessionInfo));
            var restored = (SessionInfo)getAs.Invoke(response, null);

            Assert.That(restored, Is.Not.SameAs(source));
            Assert.That(restored.RequiresIntegrity, Is.False);
            foreach (var definition in new[] { restored.Definition, restored.RetainedDefinitions[0] })
            {
                Assert.That(definition.CourseCatalogs[0].Id, Is.EqualTo("main"));
                Assert.That(definition.CourseCatalogs[0].Courses[0].Id, Is.EqualTo("main_01"));
                Assert.That(definition.CourseCatalogs[0].Courses[0].MoveLimit, Is.EqualTo(5));
                Assert.That(definition.Manifest.CourseCatalogs, Is.EqualTo(source.Definition.Manifest.CourseCatalogs));
                Assert.That(definition.DailyGifts, Is.EqualTo(source.Definition.DailyGifts));
                Assert.That(definition.Progression.Ranks, Is.EqualTo(source.Definition.Progression.Ranks));
                Assert.That(definition.Progression.Ranks[0].Title, Is.EqualTo("Rookie"));
                var color = definition.Progression.Ranks[0].BadgeColor;
                Assert.That(color.R, Is.EqualTo(0.03f));
                Assert.That(color.G, Is.EqualTo(0.45f));
                Assert.That(color.B, Is.EqualTo(0.48f));
                Assert.That(color.A, Is.EqualTo(1f));
                Assert.That(definition.Club.Tiers, Is.EqualTo(source.Definition.Club.Tiers));
                Assert.That(definition.Catalogs[0].Items[0].Grants, Is.EqualTo(source.Definition.Catalogs[0].Items[0].Grants));
                Assert.That(definition.Manifest.Version, Is.EqualTo(source.Definition.Version));
                Assert.That(definition.Manifest.Abilities, Is.EqualTo(source.Definition.Manifest.Abilities));
                Assert.That(definition.Manifest.Catalogs, Is.EqualTo(source.Definition.Manifest.Catalogs));
                Assert.That(definition.Abilities[0].Id, Is.EqualTo("undo"));
                Assert.That(definition.Abilities[0].CoinsPrice, Is.EqualTo(5));
                Assert.That(definition.Abilities[0].InitialFreeUses, Is.EqualTo(2));
                Assert.That(definition.Abilities[0].WeeklyFreeUses, Is.EqualTo(3));
                Assert.That(definition.Abilities[0].MaxUsesPerAttempt, Is.EqualTo(4));
                Assert.That(definition.Abilities[1].Effect, Is.EqualTo(AbilityEffect.Magnet));
                Assert.That(definition.Catalogs[0].Id, Is.EqualTo("main"));
                Assert.That(definition.Catalogs[0].Window.Kind, Is.EqualTo(SaleKind.Scheduled));
                Assert.That(definition.Catalogs[0].Window.StartsAt, Is.EqualTo(1000));
                Assert.That(definition.Catalogs[0].Window.DurationSeconds, Is.EqualTo(600));
                var offer = definition.Catalogs[0].Offers[0];
                Assert.That(offer.CatalogListingId, Is.EqualTo("coin_bundle"));
                Assert.That(offer.Window.Kind, Is.EqualTo(SaleKind.FirstWin));
                Assert.That(offer.Window.FirstWinCourseId, Is.EqualTo("main_01"));
                Assert.That(offer.Window.DurationSeconds, Is.EqualTo(120));
            }
            restored.Definition.DailyGifts[0].Coins = 999;
            restored.Definition.Progression.Ranks[0].MinimumLevel = 999;
            restored.Definition.Club.Tiers[1].Bounces = 999;
            restored.Definition.Catalogs[0].Items[0].Grants[0].Amount = 999;
            Assert.That(source.Definition.DailyGifts[0].Coins, Is.EqualTo(10));
            Assert.That(source.Definition.Progression.Ranks[0].MinimumLevel, Is.EqualTo(1));
            Assert.That(source.Definition.Club.Tiers[1].Bounces, Is.EqualTo(1));
            Assert.That(source.Definition.Catalogs[0].Items[0].Grants[0].Amount, Is.EqualTo(50));
        }
    }
}
