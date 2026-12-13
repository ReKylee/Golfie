using System.Collections;
using System.Linq;
using Golfie.Contracts;
using Golfie.Economy.Tests;
using Golfie.Save;
using Golfie.UI.Rewards;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public sealed class DailyRewardTests : GameSceneFixture
    {
        private static readonly int[] ScheduleLengths = { 1, 17 };

        [UnityTest]
        public IEnumerator HomeCreatesOneTilePerAssignedGift([ValueSource(nameof(ScheduleLengths))] int count)
        {
            Configure(ShippedConfig);
            var assigned = Save.Session.Definition;
            assigned.DailyGifts = Enumerable.Range(0, count).Select(i => new RewardDefinition { Coins = i + 10 }).ToArray();
            Save.Assign(assigned);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var daily = Field<DailyRewardPopup>(Object.FindAnyObjectByType<HomeScreen>(), "dailyRewardPopup");
            var tiles = daily.GetComponentsInChildren<DailyRewardTile>(true);
            Assert.That(tiles.Length, Is.EqualTo(count));

            // A square viewport leaves less vertical space than a phone in portrait.
            var viewport = (RectTransform)daily.transform;
            viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, viewport.rect.width);
            daily.Open(count);
            Assert.That(daily.GetComponentsInChildren<DailyRewardTile>(), Is.EqualTo(tiles));
            Assert.That(Field<TMP_Text>(daily, "summaryLabel").text, Does.Contain($"+{count + 9} coins"));
            if (count == 1)
                Assert.That(((RectTransform)tiles[0].transform).anchoredPosition.x, Is.Zero);
            else
            {
                var scroll = daily.GetComponentInChildren<ScrollRect>();
                Assert.That(scroll.vertical, Is.True);
                Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(0f));
                var summary = Field<TMP_Text>(daily, "summaryLabel");
                Assert.That(Field<TMP_Text>(daily, "swipeHint").text, Does.Contain($"Swipe to see all {count} days"));
                summary.ForceMeshUpdate();
                Assert.That(summary.isTextOverflowing, Is.False);
                yield return new WaitForSeconds(0.65f);
                var title = daily.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "Title");
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, title.transform);
                Assert.That(bounds.max.y, Is.LessThan(viewport.rect.yMax));
            }
        }

        [UnityTest]
        public IEnumerator AssignmentChangesGiftAmountsWithoutReplacingUnchangedTiles()
        {
            var config = ShippedConfig;
            Configure(config);
            string authoredBefore = JsonUtility.ToJson(config);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var daily = Field<DailyRewardPopup>(Object.FindAnyObjectByType<HomeScreen>(), "dailyRewardPopup");
            var tiles = daily.GetComponentsInChildren<DailyRewardTile>(true);
            var assigned = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
            assigned.DailyGifts[0].Coins = 901;
            assigned.DailyGifts[0].Diamonds = 2;
            Save.Assign(assigned);
            yield return null;
            daily.Open(1);
            Assert.That(daily.GetComponentsInChildren<DailyRewardTile>(), Is.EqualTo(tiles));
            Assert.That(Field<TMP_Text>(daily, "summaryLabel").text, Does.Contain("+901 coins").And.Contain("+2 diamonds"));
            Assert.That(Field<TMP_Text>(tiles[0], "amount").text, Is.EqualTo("901 + 2"));
            Assert.That(JsonUtility.ToJson(config), Is.EqualTo(authoredBefore));
            Assert.That(Save.Load(SaveKeys.Coins), Is.Zero, "Previewing an assigned gift must not grant it.");

            assigned = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
            assigned.DailyGifts = new[] { new RewardDefinition { Diamonds = 5 } };
            Save.Assign(assigned);
            yield return null;
            daily.Open(1);
            Assert.That(daily.GetComponentsInChildren<DailyRewardTile>().Length, Is.EqualTo(1));
            Assert.That(Field<TMP_Text>(daily, "summaryLabel").text, Does.Contain("+5 diamonds"));
        }

        [UnityTest]
        public IEnumerator PreviewingTheLastGiftDoesNotChangeTheConfirmedDay()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            Save.Confirm((SaveKeys.GiftDay, 1));
            var daily = Field<DailyRewardPopup>(home, "dailyRewardPopup");
            long revision = Save.Load(SaveKeys.Revision);
            daily.Open(7);
            Assert.That(Field<TMP_Text>(daily, "summaryLabel").text, Does.Contain("+1 diamond"));
            Assert.That(Field<TMP_Text>(daily, "nextLabel").text, Does.Contain("Day 1 tomorrow"));
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revision));
            Assert.That(Save.Load(SaveKeys.GiftDay), Is.EqualTo(1));
        }
    }
}
