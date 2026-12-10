#nullable enable
using System;
using System.Collections.Generic;
using Golfie.Contracts;
using Golfie.Save;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Golfie.Cloud.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class ExperienceTests
    {
        private const long Now = 1_800_000_000;
        private const string AttemptId = "11223344556677889900aabbccddeeff";

        [Test]
        public void ExistingAttemptUsesItsVersionedXpAndRejectsReplacementRules()
        {
            var retained = new EconomyRules(EconomyRulesTests.Definition());
            var next = EconomyRulesTests.Definition();
            next.Version = 2;
            next.Wins.XpCompletion = 1_000_000;
            next.Progression = new ProgressionDefinition
            {
                InitialRequirement = 1, Growth = 1, MaximumRequirement = 1,
                Ranks = next.Progression.Ranks
            };
            var active = new EconomyRules(next);
            var request = Win();
            var wrongVersion = State();

            Assert.That(active.Evaluate(wrongVersion, request, "hash", Now).Status,
                Is.EqualTo(CommandStatus.RulesChanged));
            Assert.That(wrongVersion.Changes, Is.Empty);
            var state = State();
            var result = retained.Evaluate(state, request, "hash", Now);

            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(result.Results[0].Xp, Is.EqualTo(140));
            Assert.That(state.Load(SaveKeys.Experience), Is.EqualTo(640));
            Assert.That(result.Changes[SaveKeys.Experience.Name], Is.EqualTo(640));
            Assert.That(result.Revision, Is.EqualTo(1));
        }

        [Test]
        public void SubmittedXpAndLevelCannotChangeTheVerifiedCommandOrGrant()
        {
            var request = Win();
            string expectedHash = RequestFingerprint.Batch("project/environment/player", request);
            var json = JObject.FromObject(request);
            json["Experience"] = int.MaxValue;
            json["Level"] = int.MaxValue;
            var command = (JObject)json["Commands"]![0]!;
            command["Xp"] = int.MaxValue;
            command["Experience"] = int.MaxValue;
            command["Level"] = int.MaxValue;
            var submitted = json.ToObject<ExecuteBatchRequest>();
            var state = State();
            var result = new EconomyRules(EconomyRulesTests.Definition())
                .Evaluate(state, submitted, expectedHash, Now);

            Assert.That(RequestFingerprint.Batch("project/environment/player", submitted), Is.EqualTo(expectedHash));
            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(result.Results[0].Xp, Is.EqualTo(140));
            Assert.That(state.Load(SaveKeys.Experience), Is.EqualTo(640));
        }

        private static ExecuteBatchRequest Win() => new()
        {
            BatchId = Guid.NewGuid().ToString("N"),
            Commands = new[]
            {
                new GameCommand
                {
                    Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Win,
                    RulesVersion = 1, AttemptId = AttemptId, CourseId = "1",
                    RemainingMoves = 3, CoinPickups = 3, StickerBits = 1
                }
            }
        };

        private static PlayerData State() => new(new Dictionary<string, object>
        {
            [SaveKeys.Experience.Name] = 500,
            [SaveKeys.Attempt.Name] = new AttemptData
            {
                Id = AttemptId, CourseId = "1", RulesVersion = 1, StartedAt = Now - 10
            }
        });
    }
}
