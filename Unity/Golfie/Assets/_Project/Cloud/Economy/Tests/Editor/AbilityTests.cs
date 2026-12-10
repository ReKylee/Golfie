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
    public sealed class AbilityTests
    {
        private const long Now = 1_800_000_000;
        private const string AttemptId = "11223344556677889900aabbccddeeff";

        [Test]
        public void AssignedAbilityChargesItsPriceAndRecordsItsUse()
        {
            var definition = EconomyRulesTests.Definition();
            definition.Abilities[0].WeeklyFreeUses = 0;
            var state = State();
            var result = new EconomyRules(definition).Evaluate(state, Use("undo"), "hash", Now);
            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(result.Changes[SaveKeys.Coins.Name], Is.EqualTo(90));
            Assert.That(result.Attempt.AbilityUses["undo"], Is.EqualTo(1));
        }

        [Test]
        public void FreeUsesPrecedeTheConfiguredPrice()
        {
            var definition = EconomyRulesTests.Definition();
            definition.Abilities[0].InitialFreeUses = 1;
            definition.Abilities[0].WeeklyFreeUses = 0;
            var rules = new EconomyRules(definition);
            var state = State();
            var first = rules.Evaluate(state, Use("undo"), "first", Now);
            Assert.That(first.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(first.Changes.ContainsKey(SaveKeys.Coins.Name), Is.False);
            var saved = state.Changes.ToDictionary(pair => pair.Key, pair => pair.Value);
            saved[SaveKeys.Coins.Name] = 100;
            var next = Use("undo");
            next.ExpectedRevision = first.Revision;
            var second = rules.Evaluate(new PlayerData(saved), next, "second", Now);
            Assert.That(second.Changes[SaveKeys.Coins.Name], Is.EqualTo(90));
            Assert.That(second.Attempt.AbilityUses["undo"], Is.EqualTo(2));
        }

        [Test]
        public void MagnetCannotBeActivatedTwiceInOneAttempt()
        {
            var rules = new EconomyRules(EconomyRulesTests.Definition());
            var state = State();
            var first = rules.Evaluate(state, Use("magnet"), "first", Now);
            var second = Use("magnet");
            second.ExpectedRevision = first.Revision;
            var saved = new PlayerData(state.Changes);
            var result = rules.Evaluate(saved, second, "second", Now);
            Assert.That(result.Reason, Is.EqualTo("ability_limit_reached"));
            Assert.That(saved.Changes, Is.Empty);
        }

        [Test]
        public void ASecondIdCannotBypassAnEffectLimit()
        {
            var definition = EconomyRulesTests.Definition();
            definition.Abilities = new[] { definition.Abilities[1], new AbilityDefinition
            {
                Id = "discount_magnet", Effect = AbilityEffect.Magnet, CoinsPrice = 1, MaxUsesPerAttempt = 1
            } };
            Assert.That(() => new EconomyIndex(definition), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void UnknownOrUnsupportedAbilitiesCannotBeChargedOrApplied()
        {
            var state = State();
            Assert.That(new EconomyRules(EconomyRulesTests.Definition()).Evaluate(state, Use("arbitrary"), "hash", Now).Reason,
                Is.EqualTo("ability_unavailable"));
            Assert.That(state.Changes, Is.Empty);
            var definition = EconomyRulesTests.Definition();
            definition.Abilities[0].Effect = (AbilityEffect)999;
            Assert.That(() => new EconomyIndex(definition), Throws.TypeOf<ArgumentException>());
        }

        [Test]
        public void AbilityRequestBindsTheAttemptCourseAndFingerprint()
        {
            var request = Use("undo");
            string hash = RequestFingerprint.Batch("project/environment/player", request);
            request.Commands[0].AbilityId = "magnet";
            Assert.That(RequestFingerprint.Batch("project/environment/player", request), Is.Not.EqualTo(hash));
            request.Commands[0].CourseId = "2";
            Assert.That(new EconomyRules(EconomyRulesTests.Definition()).Evaluate(State(), request, "hash", Now).Reason,
                Is.EqualTo("attempt_changed"));
        }

        [Test]
        public void InvalidOrOverflowingUsageCannotWrapTheCounter()
        {
            var state = State();
            state.Load(SaveKeys.Attempt).AbilityUses["undo"] = int.MaxValue;
            Assert.That(new EconomyRules(EconomyRulesTests.Definition()).Evaluate(state, Use("undo"), "hash", Now).Reason,
                Is.EqualTo("amount_overflow"));
        }

        private static PlayerData State() => new(new Dictionary<string, object>
        {
            [SaveKeys.Coins.Name] = 100,
            [SaveKeys.Attempt.Name] = new AttemptData
            {
                Id = AttemptId, CourseId = "1", RulesVersion = 1, StartedAt = Now - 10
            }
        });

        private static ExecuteBatchRequest Use(string id) => new()
        {
            BatchId = Guid.NewGuid().ToString("N"), Commands = new[]
            {
                new GameCommand { Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.UseAbility,
                    AbilityId = id, AttemptId = AttemptId, CourseId = "1", RulesVersion = 1 }
            }
        };
    }
}
