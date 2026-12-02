using Golfie.Meta;
using NUnit.Framework;
using UnityEngine;

namespace Golfie.Meta.Tests
{
    public class RankTableTests
    {
        private RankTable _table;

        [SetUp]
        public void SetUp()
        {
            _table = ScriptableObject.CreateInstance<RankTable>();
            JsonUtility.FromJsonOverwrite(
                "{\"ranks\":[{\"name\":\"Caddie\",\"xp\":0},{\"name\":\"Member\",\"xp\":100},{\"name\":\"Captain\",\"xp\":250}]}",
                _table);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_table);

        [Test]
        public void NewPlayerIsFirstRankWithNoProgress()
        {
            RankTable.Standing standing = _table.Evaluate(0);
            Assert.AreEqual(0, standing.Index);
            Assert.AreEqual(0f, standing.Progress);
            Assert.AreEqual(100, standing.XpForNextRank);
        }

        [Test]
        public void ReachingAThresholdStartsTheNextRank()
        {
            RankTable.Standing standing = _table.Evaluate(100);
            Assert.AreEqual("Member", standing.Rank.name);
            Assert.AreEqual(0, standing.XpIntoRank);
            Assert.AreEqual(150, standing.XpForNextRank);
        }

        [Test]
        public void ProgressIsMeasuredWithinTheRank()
        {
            RankTable.Standing standing = _table.Evaluate(175);
            Assert.AreEqual(1, standing.Index);
            Assert.AreEqual(0.5f, standing.Progress, 1e-5f);
        }

        [Test]
        public void TopRankIsFullAndHasNoNextRank()
        {
            RankTable.Standing standing = _table.Evaluate(9000);
            Assert.AreEqual(2, standing.Index);
            Assert.IsTrue(standing.IsTopRank);
            Assert.AreEqual(1f, standing.Progress);
        }

        [Test]
        public void NegativeXpCountsAsNone()
        {
            RankTable.Standing standing = _table.Evaluate(-50);
            Assert.AreEqual(0, standing.Index);
            Assert.AreEqual(0, standing.XpIntoRank);
        }
    }
}
