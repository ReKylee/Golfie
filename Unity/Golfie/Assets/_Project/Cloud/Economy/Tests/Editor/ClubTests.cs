#nullable enable
using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class ClubTests
    {
        [TestCase(0, 1, 400)]
        [TestCase(1, 2, 300)]
        public void UpgradeChargesTheAssignedTierIncludingTheFreeBaseIndex(int current, int next, int remaining)
        {
            var data = State(current);
            var result = new EconomyRules(EconomyRulesTests.Definition())
                .Evaluate(data, Upgrade(next), "hash", 1_800_000_000);

            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(data.Load(SaveKeys.Coins), Is.EqualTo(remaining));
            Assert.That(data.Load(SaveKeys.ClubTier), Is.EqualTo(next));
            Assert.That(result.Results[0].CoinsDelta, Is.EqualTo(remaining - 500));
        }

        [TestCase(0, 2)]
        [TestCase(2, 3)]
        public void AClientCannotSkipOrInventClubTiers(int current, int next)
        {
            var data = State(current);
            var result = new EconomyRules(EconomyRulesTests.Definition())
                .Evaluate(data, Upgrade(next), "hash", 1_800_000_000);

            Assert.That(result.Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(data.Changes, Is.Empty);
            Assert.That(data.Load(SaveKeys.Coins), Is.EqualTo(500));
            Assert.That(data.Load(SaveKeys.ClubTier), Is.EqualTo(current));
        }

        [Test]
        public void InvalidGuideValuesCannotEnterTheAssignedRulesCache()
        {
            var definition = EconomyRulesTests.Definition();
            definition.Club.Tiers[1].LengthMultiplier = float.NaN;
            Assert.That(() => new EconomyRules(definition), Throws.TypeOf<ArgumentException>());
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AnUpgradeCannotReduceTheAssignedGuide(bool length)
        {
            var definition = EconomyRulesTests.Definition();
            if (length) definition.Club.Tiers[2].LengthMultiplier = 1.5f;
            else definition.Club.Tiers[2].Bounces = 0;
            Assert.That(() => new EconomyRules(definition), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void FeatureUnlockMustReferenceAnAuthoredTier()
        {
            var definition = EconomyRulesTests.Definition();
            definition.Club.PortalTier = definition.Club.Tiers.Length;
            Assert.That(() => new EconomyRules(definition), Throws.TypeOf<ArgumentException>());
        }

        private static PlayerData State(int tier) => new(new Dictionary<string, object>
        {
            [SaveKeys.ClubTier.Name] = tier, [SaveKeys.Coins.Name] = 500
        });

        private static ExecuteBatchRequest Upgrade(int tier) => new()
        {
            BatchId = Guid.NewGuid().ToString("N"),
            Commands = new[]
            {
                new GameCommand
                {
                    Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Upgrade,
                    RulesVersion = 1, Tier = tier
                }
            }
        };
    }
}
