using System.Collections;
using System.Linq;
using System.Reflection;
using Golfie.Courses;
using Golfie.Save;
using Golfie.Services;
using Golfie.UI;
using Golfie.UI.Rewards;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public class MapRewardTests : GameSceneFixture
    {
        private static readonly int[] ScheduleLengths = { 1, 17 };
        private static EconomyConfig ShippedConfig => AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset");

        [UnityTest]
        public IEnumerator HomeCreatesOneTilePerGift([ValueSource(nameof(ScheduleLengths))] int count)
        {
            var config = Object.Instantiate(ShippedConfig);
            try
            {
                using var asset = new SerializedObject(config);
                var gifts = asset.FindProperty("economy.dailyGifts");
                gifts.arraySize = count;
                for (int i = 0; i < count; i++)
                    gifts.GetArrayElementAtIndex(i).boxedValue = new DailyGift(Currency.Coins(i + 10));
                asset.ApplyModifiedPropertiesWithoutUndo();
                Configure(config);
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
                    Assert.That(summary.text, Does.Contain($"Swipe to see all {count} days"));
                    summary.ForceMeshUpdate();
                    Assert.That(summary.isTextOverflowing, Is.False);
                    yield return new WaitForSeconds(0.65f);
                    var title = daily.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "Title");
                    var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, title.transform);
                    Assert.That(bounds.max.y, Is.LessThan(viewport.rect.yMax));
                }
            }
            finally
            {
                Object.Destroy(config);
            }
        }

        [UnityTest]
        public IEnumerator WinUpdatesMembershipWalletAndNextHole()
        {
            var config = ShippedConfig;
            var courses = Configure(config);
            var course = courses.Courses[0];
            string contentBefore = JsonUtility.ToJson(courses);
            var save = ServiceProvider.Save;
            var economy = ServiceProvider.Economy;
            Assert.That(ServiceProvider.Config.Economy, Is.SameAs(config.Economy));
            Assert.That(ServiceProvider.Config.Courses, Is.SameAs(courses.Courses));

            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            var card = Object.FindAnyObjectByType<MembershipCard>();
            yield return new WaitUntil(() => save.Load(SaveKeys.LastReceipt).Revision > 0,
                System.TimeSpan.FromSeconds(5), () => Assert.Fail("The daily gift was not saved."));
            Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("Hole 1"));
            AssertPlayableHoles(home, 1);
            var first = home.GetComponentsInChildren<LevelNode>().Single(n => n.GetComponent<Button>().IsInteractable());
            var flag = Field<RectTransform>(first, "flag");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/LevelNode.prefab");
            float lowered = Field<RectTransform>(prefab.GetComponent<LevelNode>(), "flag").sizeDelta.y;
            Assert.That(flag.sizeDelta.y, Is.EqualTo(lowered));
            Assert.That(Field<TMP_Text>(card, "rankName").text, Is.EqualTo("Caddie"));

            var daily = Field<DailyRewardPopup>(home, "dailyRewardPopup");
            var popup = daily.GetComponent<Popup>();
            yield return new WaitUntil(() => popup.isActiveAndEnabled,
                System.TimeSpan.FromSeconds(5), () => Assert.Fail("The daily gift popup did not open."));
            var reward = popup.GetComponentsInChildren<TMP_Text>().Single(x => x.name == "Reward");
            Assert.That(reward.text, Does.Contain("Collected").And.Contain("+50 coins"));
            var headings = popup.GetComponentsInChildren<TMP_Text>().Where(x => x.name == "Day");
            Assert.That(headings.Select(x => x.text), Is.EquivalentTo(Enumerable.Range(1, 7).Select(i => $"DAY {i}")));
            var icons = popup.GetComponentsInChildren<Image>();
            Assert.That(icons.Single(x => x.name == "Today").transform.parent.name, Is.EqualTo("Day 1"));
            Assert.That(icons.Single(x => x.name == "Collected").transform.parent.name, Is.EqualTo("Day 1"));
            Assert.That(icons.Single(x => x.name == "Diamond").transform.parent.name, Is.EqualTo("Day 7"));
            var group = popup.GetComponent<CanvasGroup>();
            yield return new WaitUntil(() => group.alpha >= 1f,
                System.TimeSpan.FromSeconds(3), () => Assert.Fail("The daily gift popup stayed hidden."));
            Assert.That(icons.Single(x => x.name == "Check").sprite, Is.Not.Null);
            Assert.That(icons.Single(x => x.name == "Laurels").sprite, Is.Not.Null);
            Assert.That(save.Load(SaveKeys.Coins), Is.EqualTo(50));
            reward.ForceMeshUpdate();
            Assert.That(reward.isTextOverflowing, Is.False);
            popup.GetComponentsInChildren<Button>().Single(x => x.name == "Backdrop").onClick.Invoke();
            yield return new WaitUntil(() => !popup.isActiveAndEnabled,
                System.TimeSpan.FromSeconds(3), () => Assert.Fail("The daily gift popup did not close."));

            // Reopen after interrupting the entrance and preview the last day without a claim.
            var revision = save.Load(SaveKeys.LastReceipt).Revision;
            var original = popup.GetComponentsInChildren<DailyRewardTile>(true);
            daily.Open(7);
            Assert.That(reward.text, Does.Contain("+1 diamond").And.Contain("Day 1 tomorrow"));
            var tiles = popup.GetComponentsInChildren<DailyRewardTile>();
            Assert.That(tiles, Is.EqualTo(original));
            Assert.That(tiles.All(t => t.transform.localScale.x == 0f), Is.True);
            var marks = popup.GetComponentsInChildren<Image>().Where(x => x.name == "Collected").ToArray();
            Assert.That(marks.Length, Is.EqualTo(7));
            yield return new WaitForSeconds(1.1f);
            Assert.That(tiles.All(t => t.transform.localScale == Vector3.one), Is.True);
            Assert.That(marks.All(m => m.transform.localScale == Vector3.one), Is.True);
            Assert.That(save.Load(SaveKeys.LastReceipt).Revision, Is.EqualTo(revision));
            Assert.That(save.Load(SaveKeys.GiftDay), Is.EqualTo(1));
            popup.Close();
            yield return new WaitUntil(() => !popup.isActiveAndEnabled,
                System.TimeSpan.FromSeconds(3), () => Assert.Fail("The preview did not close."));

            var begin = economy.ExecuteAsync(EconomyRequest.Begin(config.Economy, save.Load(SaveKeys.LastReceipt), course)).AsTask();
            yield return new WaitUntil(() => begin.IsCompleted);
            Assert.That(begin.GetAwaiter().GetResult().Status, Is.EqualTo(EconomyStatus.Applied));
            var claim = EconomyRequest.Win(save.Load(SaveKeys.LastReceipt), remainingMoves: 1, coinPickups: 2, stickerBits: course.AvailableStickerBits);
            var win = economy.ExecuteAsync(claim).AsTask();
            yield return new WaitUntil(() => win.IsCompleted);
            Assert.That(win.GetAwaiter().GetResult().Win.Xp, Is.EqualTo(140));

            Assert.That(Field<TMP_Text>(card, "accountLevel").text, Is.EqualTo("2"));
            Assert.That(Field<TMP_Text>(card, "rankName").text, Is.EqualTo("Junior Member"));
            Assert.That(Field<TMP_Text>(card, "xpLabel").text, Is.EqualTo("40 / 150 XP"));

            var labels = Object.FindObjectsByType<CurrencyLabel>();
            var coins = Field<TMP_Text>(labels.Single(x => x.name == "Coins"), "label");
            var diamonds = Field<TMP_Text>(labels.Single(x => x.name == "Diamonds"), "label");
            var fill = Field<RectTransform>(card, "xpFill");
            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline &&
                   (coins.text != "160" || diamonds.text != "0" || Mathf.Abs(fill.anchorMax.x - 40f / 150f) > 0.001f))
                yield return null;
            Assert.That(coins.text, Is.EqualTo("160"));
            Assert.That(diamonds.text, Is.EqualTo("0"));
            Assert.That(fill.anchorMax.x, Is.EqualTo(40f / 150f).Within(0.001f));

            home.enabled = false;
            home.enabled = true;

            var iris = Field<Image>(home, "iris").gameObject;
            deadline = Time.realtimeSinceStartup + 8f;
            while (iris.activeSelf && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(iris.activeSelf, Is.False, "Map reveal did not finish.");
            Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("Hole 2"));
            AssertPlayableHoles(home, 2);
            yield return new WaitUntil(() => flag.sizeDelta.y > lowered,
                System.TimeSpan.FromSeconds(3), () => Assert.Fail("The first win did not raise the flag."));
            Assert.That(popup.isActiveAndEnabled, Is.False, "The same gift must not be shown twice.");
            var last = save.Load(SaveKeys.LastReceipt);
            home.ShowDailyReward();
            Assert.That(popup.isActiveAndEnabled, Is.True);
            Assert.That(save.Load(SaveKeys.Coins), Is.EqualTo(160));
            popup.Close();

            Assert.That(save.Load(SaveKeys.LastReceipt), Is.EqualTo(last));
            yield return new WaitUntil(() => !popup.isActiveAndEnabled,
                System.TimeSpan.FromSeconds(3), () => Assert.Fail("The popup did not close."));
            home.PlayLevel(2);
            Assert.That(iris.activeSelf, Is.False, "A direct call bypassed the locked button.");
            Course selected = null;
            var chosen = (UnityEvent<Course>)typeof(HomeScreen).GetField("levelChosen", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(home);
            chosen.AddListener(layout => selected = layout);
            first.GetComponent<Button>().onClick.Invoke();
            Assert.That(iris.activeSelf, Is.True, "A completed hole must remain replayable.");
            yield return new WaitUntil(() => selected != null,
                System.TimeSpan.FromSeconds(5), () => Assert.Fail("The shot did not select a course."));
            Assert.That(selected, Is.SameAs(course));
            Assert.That(JsonUtility.ToJson(courses), Is.EqualTo(contentBefore));
        }

        private static void AssertPlayableHoles(HomeScreen home, int unlocked)
        {
            using var serialized = new SerializedObject(home);
            var levels = serialized.FindProperty("levels");
            var courses = ServiceProvider.Config.Courses;
            Assert.That(levels.arraySize, Is.EqualTo(courses.Count));
            for (int i = 0; i < levels.arraySize; i++)
            {
                var node = (LevelNode)levels.GetArrayElementAtIndex(i).objectReferenceValue;
                Assert.That(node.Course, Is.SameAs(courses[i]));
                Assert.That(Field<TMP_Text>(node, "number").text, Is.EqualTo($"Hole {i + 1}"));
                Assert.That(node.GetComponent<Button>().IsInteractable(), Is.EqualTo(i < unlocked), $"Hole {i + 1}");
            }
        }
    }
}
