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
            Save.Confirm((SaveKeys.BestStars(original.Courses[0].Id), 1));
            yield return null;
            AssertPlayableHoles(home, 2);
            assigned.CourseCatalogs = new[]
            {
                new CourseCatalogDefinition { Id = original.Id, Courses = original.Courses.Take(1).ToArray() },
                new CourseCatalogDefinition { Id = "other", Courses = original.Courses.Skip(1).ToArray() }
            };
            Save.Assign(assigned);
            home.PlayLevel(1);
            Assert.That(home.IsReady, Is.True, "A click before LateUpdate must not choose a removed course.");
            yield return null;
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
            home.PlayNext();
            Assert.That(home.IsReady, Is.True, "Play must use the latest available area before LateUpdate.");
            yield return null;
            Assert.That(ServiceProvider.Economy.Courses.Count, Is.Zero);
            Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("No courses available"));
            for (int i = 0; i < levels.arraySize; i++)
                Assert.That(((LevelNode)levels.GetArrayElementAtIndex(i).objectReferenceValue).gameObject.activeSelf, Is.False);
            Assert.DoesNotThrow(home.PlayNext);
        }

        [UnityTest]
        public IEnumerator AssignmentAndProgressShareOneMapRefreshWhileShowUpdatesItsFocusImmediately()
        {
            var courses = Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return Ready(home);
            int starReads = 0;
            Save.ReadObserved = key =>
            {
                if (key.StartsWith("course_", System.StringComparison.Ordinal) &&
                    key.EndsWith("_stars", System.StringComparison.Ordinal)) starReads++;
            };

            Save.Confirm((SaveKeys.Coins, 1));
            Assert.That(starReads, Is.Zero);
            yield return null;
            int oneRefresh = starReads;
            Assert.That(oneRefresh, Is.GreaterThan(0));

            starReads = 0;
            Save.Assign(Golfie.Editor.Economy.EconomyResources.LoadDefinition());
            Save.Confirm((SaveKeys.Coins, 2));
            Save.SetOnline(false);
            Assert.That(starReads, Is.Zero, "Save notifications must not refresh the same map repeatedly in one frame.");
            yield return null;
            Assert.That(starReads, Is.EqualTo(oneRefresh));
            AssertPlayableHoles(home, 1);
            yield return null;
            Assert.That(starReads, Is.EqualTo(oneRefresh), "A clean map must not keep scanning its courses.");

            starReads = 0;
            Save.Confirm((SaveKeys.BestStars(courses[0].Id), 2));
            Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("Hole 1"));
            home.Show();
            Assert.That(starReads, Is.GreaterThan(0));
            Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("Hole 2"),
                "An explicit reveal must choose its focus from the latest progress before the next frame.");
            int revealReads = starReads;
            yield return Ready(home);
            Assert.That(starReads, Is.EqualTo(revealReads));
        }

        [UnityTest]
        public IEnumerator UnchangedNodesKeepTheirPulseAndFlagAnimationWhileAdoptingTheLatestCourse()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/LevelNode.prefab");
            var node = Object.Instantiate(prefab).GetComponent<LevelNode>();
            try
            {
                node.BindSlot(0, () => { });
                var course = new CourseDefinition { Id = "first" };
                var plate = Field<RectTransform>(node, "plate");
                var flag = Field<RectTransform>(node, "flag");
                float lowered = flag.sizeDelta.y;
                using var serialized = new SerializedObject(node);
                float raised = serialized.FindProperty("raisedHeight").floatValue;
                node.Show(course, 0, true, true, 0f);
                yield return new WaitForSeconds(0.2f);
                Vector3 pulsing = plate.localScale;
                Assert.That(pulsing.x, Is.GreaterThan(1f));

                var replacement = new CourseDefinition { Id = course.Id, MoveLimit = 10 };
                node.Show(replacement, 0, true, true, 0f);
                Assert.That(node.Course, Is.SameAs(replacement));
                Assert.That(plate.localScale, Is.EqualTo(pulsing), "An unchanged next hole must keep its running pulse.");

                node.Show(replacement, 1, true, false, 0f);
                Assert.That(plate.localScale, Is.EqualTo(Vector3.one));
                yield return new WaitForSeconds(0.15f);
                float rising = flag.sizeDelta.y;
                Assert.That(rising, Is.GreaterThan(lowered));
                Assert.That(rising, Is.Not.EqualTo(raised).Within(0.01f));
                node.Show(replacement, 3, true, false, 0f);
                Assert.That(flag.sizeDelta.y, Is.EqualTo(rising), "More stars must not interrupt the same flag raise.");
                yield return new WaitForSeconds(0.9f);
                Assert.That(flag.sizeDelta.y, Is.EqualTo(raised).Within(0.01f));

                node.Show(new CourseDefinition { Id = "another" }, 0, false, false, 0f);
                Assert.That(node.CanPlay, Is.False);
                Assert.That(flag.sizeDelta.y, Is.EqualTo(lowered));
                Assert.That(plate.localScale, Is.EqualTo(Vector3.one));
            }
            finally { Object.Destroy(node.gameObject); }
        }

        [UnityTest]
        public IEnumerator ReenabledNodesRestoreTheirPulseAndCompletedFlag()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Prefabs/LevelNode.prefab");
            var node = Object.Instantiate(prefab).GetComponent<LevelNode>();
            try
            {
                node.BindSlot(0, () => { });
                var course = new CourseDefinition { Id = "first" };
                var plate = Field<RectTransform>(node, "plate");
                var flag = Field<RectTransform>(node, "flag");
                using var serialized = new SerializedObject(node);
                float raised = serialized.FindProperty("raisedHeight").floatValue;
                node.Show(course, 0, true, true, 0f);
                yield return new WaitForSeconds(0.2f);

                node.gameObject.SetActive(false);
                node.gameObject.SetActive(true);
                Assert.That(plate.localScale, Is.EqualTo(Vector3.one));
                yield return new WaitForSeconds(0.2f);
                Assert.That(plate.localScale.x, Is.GreaterThan(1f), "Re-enabling must restart the cancelled pulse.");

                node.Show(course, 1, true, false, 0f);
                yield return new WaitForSeconds(0.15f);
                node.enabled = false;
                node.enabled = true;
                Assert.That(flag.sizeDelta.y, Is.EqualTo(raised).Within(0.01f));
                Assert.That(node.CanPlay, Is.True);
                Assert.That(plate.localScale, Is.EqualTo(Vector3.one));
            }
            finally { Object.Destroy(node.gameObject); }
        }

        private static IEnumerator Ready(HomeScreen home)
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!home.IsReady && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(home.IsReady, Is.True);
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
