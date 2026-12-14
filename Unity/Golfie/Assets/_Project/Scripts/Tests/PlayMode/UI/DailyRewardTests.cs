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
            var daily = Object.FindAnyObjectByType<HomeScreen>().GetComponentInChildren<DailyRewardPopup>(true);
            // A square viewport leaves less vertical space than a phone in portrait.
            var viewport = (RectTransform)daily.transform;
            viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, viewport.rect.width);
            daily.Open(assigned.DailyGifts, count, assigned.DailyGifts[count - 1]);
            var tiles = daily.GetComponentsInChildren<DailyRewardTile>();
            Assert.That(tiles.Length, Is.EqualTo(count));
            Assert.That(Field<TMP_Text>(daily, "summaryLabel").text, Does.Contain($"+{count + 9} coins"));
            if (count == 1)
                Assert.That(((RectTransform)tiles[0].transform).anchoredPosition.x, Is.Zero);
            else
            {
                Assert.That(Field<TMP_Text>(daily, "nextLabel").text, Does.Contain("Day 1 tomorrow"));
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
        public IEnumerator ReassignmentPreservesPendingAndVisibleReceiptsUntilTheNextGift()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);
            Save.Confirm((SaveKeys.GiftDay, 1), (SaveKeys.Coins, 901), (SaveKeys.Diamonds, 2));
            Save.PendingGift = new CommandResult { Status = CommandStatus.Applied, CoinsDelta = 901, DiamondsDelta = 2 };
            var assigned = ShippedConfig;
            assigned.DailyGifts[0] = new RewardDefinition { Diamonds = 8 };
            Save.Assign(assigned);
            Save.SetOnline(true);
            var daily = home.GetComponentInChildren<DailyRewardPopup>();
            var tiles = daily.GetComponentsInChildren<DailyRewardTile>();
            Assert.That(assigned.DailyGifts[0].Diamonds, Is.EqualTo(8));
            Assert.That(assigned.DailyGifts[0].Coins, Is.Zero);

            assigned = ShippedConfig;
            assigned.DailyGifts = new[] { new RewardDefinition { Diamonds = 5 } };
            Save.Assign(assigned);
            yield return null;
            Assert.That(daily.GetComponentsInChildren<DailyRewardTile>(), Is.EqualTo(tiles));
            Assert.That(Field<TMP_Text>(daily, "summaryLabel").text, Does.Contain("+901 coins").And.Contain("+2 diamonds"));
            Assert.That(Field<TMP_Text>(tiles[0], "amount").text, Is.EqualTo("901 + 2"));

            Save.Confirm((SaveKeys.GiftDay, 1), (SaveKeys.Diamonds, 7));
            Save.PendingGift = new CommandResult { Status = CommandStatus.Applied, DiamondsDelta = 5 };
            daily.gameObject.SetActive(false);
            Canvas.ForceUpdateCanvases();
            Assert.That(daily.GetComponentsInChildren<DailyRewardTile>().Single(), Is.SameAs(tiles.Last()));
            Assert.That(Field<TMP_Text>(daily, "summaryLabel").text, Does.Contain("+5 diamonds"));
        }

        [UnityTest]
        public IEnumerator ShortenedScheduleShowsTheOriginalClaimedDayAndAmount()
        {
            Configure(ShippedConfig);
            Save.Confirm((SaveKeys.GiftDay, 7), (SaveKeys.Diamonds, 1));
            Save.PendingGift = new CommandResult { Status = CommandStatus.Applied, DiamondsDelta = 1 };
            long revision = Save.Load(SaveKeys.Revision);
            var assigned = ShippedConfig;
            assigned.DailyGifts = new[] { new RewardDefinition { Coins = 20 } };
            Save.Assign(assigned);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);
            var daily = home.GetComponentInChildren<DailyRewardPopup>();
            var receipt = daily.GetComponentsInChildren<DailyRewardTile>().Single();
            Assert.That(Field<TMP_Text>(receipt, "heading").text, Is.EqualTo("DAY 7"));
            Assert.That(Field<RectTransform>(receipt, "diamond").gameObject.activeSelf, Is.True);
            Assert.That(Field<RectTransform>(receipt, "coin").gameObject.activeSelf, Is.False);
            Assert.That(Field<TMP_Text>(daily, "summaryLabel").text, Does.Contain("+1 diamond"));
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revision));
            Assert.That(Save.Load(SaveKeys.GiftDay), Is.EqualTo(7));
        }
    }
}
