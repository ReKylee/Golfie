#nullable enable
using System;
using Golfie.Contracts;
using NUnit.Framework;

namespace GolfieEconomy.Tests
{
    [TestFixture, Category("Unit")]
    public sealed class ProgressionRulesTests
    {
        [TestCase(25, 2, 15, 16)]
        [TestCase(26, 3, 0, 20)]
        [TestCase(66, 5, 0, 20)]
        public void HandlesCapBetweenSteps(long total, long level, int into, int next)
        {
            var rules = new ProgressionRules(Definition(10, 6, 20));
            var progress = rules.Evaluate(total);
            Assert.That(progress.Level, Is.EqualTo(level));
            Assert.That(progress.XpIntoLevel, Is.EqualTo(into));
            Assert.That(progress.XpForNextLevel, Is.EqualTo(next));
        }

        [Test]
        public void AOneXpDifferenceStillMattersAtLargeTotals()
        {
            var rules = new ProgressionRules(Definition(2, 1, 2));
            Assert.That(rules.Evaluate(long.MaxValue - 2).Level, Is.EqualTo(long.MaxValue / 2));
            Assert.That(rules.Evaluate(long.MaxValue - 1).Level, Is.EqualTo(long.MaxValue / 2 + 1));
            Assert.That(rules.Evaluate(long.MaxValue).XpIntoLevel, Is.EqualTo(1));
        }

        [Test]
        public void MaximumSavedXpUsesTheAssignedCurve()
        {
            var progress = new ProgressionRules(Definition()).Evaluate(int.MaxValue);
            Assert.That(progress.Level, Is.EqualTo(2684362));
            Assert.That(progress.XpIntoLevel, Is.EqualTo(97));
            Assert.That(progress.XpForNextLevel, Is.EqualTo(800));
        }

        [Test]
        public void RanksUseAssignedThresholds()
        {
            var definition = Definition();
            definition.Ranks = new[]
            {
                new RankDefinition { Id = "beginner", Title = "beginner", BadgeColor = new RgbaColor { R = 1, G = 1, B = 1, A = 1 }, MinimumLevel = 1 },
                new RankDefinition { Id = "amateur", Title = "amateur", BadgeColor = new RgbaColor { R = 1, G = 1, B = 1, A = 1 }, MinimumLevel = 3 },
                new RankDefinition { Id = "professional", Title = "professional", BadgeColor = new RgbaColor { R = 1, G = 1, B = 1, A = 1 }, MinimumLevel = 8 }
            };
            var rules = new ProgressionRules(definition);
            Assert.That(rules.Evaluate(249).Rank.Id, Is.EqualTo("beginner"));
            Assert.That(rules.Evaluate(250).Rank.Id, Is.EqualTo("amateur"));
            Assert.That(rules.Evaluate(1749).Rank.Id, Is.EqualTo("amateur"));
            Assert.That(rules.Evaluate(1750).Rank.Id, Is.EqualTo("professional"));
            Assert.That(rules.Evaluate(int.MaxValue).Rank.Id, Is.EqualTo("professional"));
        }

        [Test]
        public void NewAssignmentsBuildTheirOwnLookupAndKeepRetainedVersions()
        {
            var retained = new ProgressionRules(Definition());
            var next = Definition();
            next.InitialRequirement = 500;
            next.Ranks[0].Id = "changed";
            next.Ranks[0].Title = "New title";
            var active = new ProgressionRules(next);
            Assert.That(retained.Evaluate(100).Level, Is.EqualTo(2));
            Assert.That(retained.Evaluate(0).Rank.Id, Is.EqualTo("beginner"));
            Assert.That(active.Evaluate(100).Level, Is.EqualTo(1));
            Assert.That(active.Evaluate(0).Rank.Title, Is.EqualTo("New title"));
        }

        [TestCase(0)]
        [TestCase(10001)]
        [TestCase(int.MaxValue)]
        public void RankThresholdsAreBoundedBeforeAllocating(int level)
        {
            var definition = Definition();
            definition.Ranks = new[]
            {
                new RankDefinition { Id = "beginner", Title = "beginner", BadgeColor = new RgbaColor { R = 1, G = 1, B = 1, A = 1 }, MinimumLevel = 1 },
                new RankDefinition { Id = "amateur", Title = "amateur", BadgeColor = new RgbaColor { R = 1, G = 1, B = 1, A = 1 }, MinimumLevel = level }
            };
            Assert.That(() => new ProgressionRules(definition), Throws.ArgumentException);
        }

        [Test]
        public void RejectsDuplicateRankIdentity()
        {
            var definition = Definition();
            definition.Ranks = new[]
            {
                new RankDefinition { Id = "beginner", Title = "beginner", BadgeColor = new RgbaColor { R = 1, G = 1, B = 1, A = 1 }, MinimumLevel = 1 },
                new RankDefinition { Id = "beginner", Title = "beginner", BadgeColor = new RgbaColor { R = 1, G = 1, B = 1, A = 1 }, MinimumLevel = 2 }
            };
            Assert.That(() => new ProgressionRules(definition), Throws.ArgumentException);
        }

        [TestCase(null)]
        [TestCase(" ")]
        public void RankTitleMustBeACompleteAssignedValue(string? title)
        {
            var definition = Definition();
            definition.Ranks[0].Title = title;
            Assert.That(() => new ProgressionRules(definition), Throws.ArgumentException);
        }

        [TestCase(-0.01f)]
        [TestCase(1.01f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void EveryColorChannelMustBeFiniteAndWithinTheUnitRange(float channel)
        {
            var colors = new[]
            {
                new RgbaColor { R = channel }, new RgbaColor { G = channel },
                new RgbaColor { B = channel }, new RgbaColor { A = channel }
            };
            foreach (var color in colors)
            {
                var definition = Definition();
                definition.Ranks[0].BadgeColor = color;
                Assert.That(() => new ProgressionRules(definition), Throws.ArgumentException);
            }
        }

        private static ProgressionDefinition Definition(int initial = 100, int growth = 50, int maximum = 800) => new()
        {
            InitialRequirement = initial,
            Growth = growth,
            MaximumRequirement = maximum,
            Ranks = new[] { new RankDefinition { Id = "beginner", Title = "beginner", BadgeColor = new RgbaColor { R = 1, G = 1, B = 1, A = 1 }, MinimumLevel = 1 } }
        };
    }}
