using System.Collections;
using System.Linq;
using Golfie.Contracts;

using Golfie.Save;
using Golfie.Services;
using Golfie.UI;
using Golfie.UI.Rewards;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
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
                Assert.That(summary.text, Does.Contain($"Swipe to see all {count} days"));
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
            var courses = Configure(config);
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
        public IEnumerator ConfirmedProgressUpdatesMembershipWalletAndNextHole()
        {
            var config = ShippedConfig;
            var courses = Configure(config);
            string rulesBefore = JsonUtility.ToJson(config);
            var authoredCourses = AssetDatabase.LoadAssetAtPath<Golfie.Courses.CourseCatalog>(
                "Assets/_Project/Data/Config/CourseCatalog.asset");
            string coursesBefore = JsonUtility.ToJson(authoredCourses);
            Assert.That(courses, Is.Not.SameAs(authoredCourses));
            Assert.That(courses.Definition, Is.SameAs(Save.Session.Definition.CourseCatalogs.Single(area => area.Id == courses.Id)));
            Assert.That(ServiceProvider.Economy.Config, Is.Not.SameAs(config));
            Assert.That(ServiceProvider.Economy.Config.Definition, Is.SameAs(Save.Session.Definition));
            Assert.That(ServiceProvider.Economy.Courses, Is.SameAs(courses));
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            var card = Object.FindAnyObjectByType<MembershipCard>();
            AssertPlayableHoles(home, 1);

            // These values represent a confirmed server snapshot; authority rules are tested in Cloud.
            Save.Confirm((SaveKeys.Coins, 160), (SaveKeys.Diamonds, 23), (SaveKeys.Experience, 140),
                (SaveKeys.BestStars(courses[0].Id), 2), (SaveKeys.GiftDay, 1));
            Assert.That(Field<TMP_Text>(card, "accountLevel").text, Is.EqualTo("2"));
            Assert.That(Field<TMP_Text>(card, "rankName").text, Is.EqualTo("Junior Member"));
            Assert.That(Field<TMP_Text>(card, "xpLabel").text, Is.EqualTo("40 / 150 XP"));
            var labels = Object.FindObjectsByType<CurrencyLabel>();
            var coins = Field<TMP_Text>(labels.Single(x => x.name == "Coins"), "label");
            var diamonds = Field<TMP_Text>(labels.Single(x => x.name == "Diamonds"), "label");
            var fill = Field<RectTransform>(card, "xpFill");
            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline &&
                   (coins.text != "160" || diamonds.text != "23" || Mathf.Abs(fill.anchorMax.x - 40f / 150f) > 0.001f))
                yield return null;
            Assert.That(coins.text, Is.EqualTo("160"));
            Assert.That(diamonds.text, Is.EqualTo("23"));
            Assert.That(fill.anchorMax.x, Is.EqualTo(40f / 150f).Within(0.001f));
            Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("Hole 2"));
            AssertPlayableHoles(home, 2);

            var assigned = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
            string rankId = ServiceProvider.Economy.Config.Progression.Evaluate(140).Rank.Id;
            int rankIndex = System.Array.FindIndex(assigned.Progression.Ranks, rank => rank.Id == rankId);
            assigned.Progression.Ranks[rankIndex].Title = "Assigned member";
            assigned.Progression.Ranks[rankIndex].BadgeColor = new RgbaColor { R = 0.03f, G = 0.45f, B = 0.48f, A = 1f };
            Save.Assign(assigned);
            Assert.That(Field<TMP_Text>(card, "rankName").text, Is.EqualTo("Assigned member"));
            Assert.That(Field<Graphic>(card, "badge").color, Is.EqualTo(new Color(0.03f, 0.45f, 0.48f, 1f)));

            var daily = Field<DailyRewardPopup>(home, "dailyRewardPopup");
            long revision = Save.Load(SaveKeys.Revision);
            daily.Open(7);
            Assert.That(Field<TMP_Text>(daily, "summaryLabel").text, Does.Contain("+1 diamond").And.Contain("Day 1 tomorrow"));
            Assert.That(Save.Load(SaveKeys.Revision), Is.EqualTo(revision));
            Assert.That(Save.Load(SaveKeys.GiftDay), Is.EqualTo(1));
            Assert.That(JsonUtility.ToJson(config), Is.EqualTo(rulesBefore));
            Assert.That(JsonUtility.ToJson(authoredCourses), Is.EqualTo(coursesBefore));
        }

        [UnityTest]
        public IEnumerator AreaChangesHideUnusedMapSlotsAndHandleAnUnavailableArea()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!home.IsReady && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(home.IsReady, Is.True);

            var assigned = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
            var original = assigned.CourseCatalogs.Single(area => area.Id == ServiceProvider.Economy.Courses.Id);
            assigned.CourseCatalogs = new[]
            {
                new CourseCatalogDefinition { Id = original.Id, Courses = original.Courses.Take(1).ToArray() },
                new CourseCatalogDefinition { Id = "other", Courses = original.Courses.Skip(1).ToArray() }
            };
            Save.Assign(assigned);
            using var serialized = new SerializedObject(home);
            var levels = serialized.FindProperty("levels");
            for (int i = 0; i < levels.arraySize; i++)
            {
                var node = (LevelNode)levels.GetArrayElementAtIndex(i).objectReferenceValue;
                Assert.That(node.gameObject.activeSelf, Is.EqualTo(i == 0));
                if (i > 0) Assert.That(node.Course, Is.Null);
            }
            Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("Hole 1"));

            assigned = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
            assigned.CourseCatalogs.Single(area => area.Id == ServiceProvider.Economy.Courses.Id).Id = "unavailable";
            Save.Assign(assigned);
            Assert.That(ServiceProvider.Economy.Courses.Count, Is.Zero);
            Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("No courses available"));
            for (int i = 0; i < levels.arraySize; i++)
                Assert.That(((LevelNode)levels.GetArrayElementAtIndex(i).objectReferenceValue).gameObject.activeSelf, Is.False);
            Assert.DoesNotThrow(home.PlayNext);
        }

        private static void AssertPlayableHoles(HomeScreen home, int unlocked)
        {
            using var serialized = new SerializedObject(home);
            var levels = serialized.FindProperty("levels");
            var courses = ServiceProvider.Economy.Courses;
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
