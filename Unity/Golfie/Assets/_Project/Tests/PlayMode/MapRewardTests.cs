using System.Collections;
using System.Linq;
using System.Reflection;
using _Project.Scripts.Services;
using Golfie.Courses;
using Golfie.Save;
using _Project.Scripts.Services.Config;
using SettingsService = _Project.Scripts.Services.Settings.SettingsService;
using Golfie.UI;
using Golfie.UI.Rewards;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public class MapRewardTests : IPrebuildSetup, IPostBuildCleanup
    {
        private string _prefix;
        private int _firstCourseId;
        private const string Startup = "Golfie.Tests.Startup";

        // Start with the runner's scene. Bootstrap would use the player's actual save.
        public void Setup()
        {
            SessionState.SetString(Startup, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
            EditorSceneManager.playModeStartScene =
                AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneManager.GetActiveScene().path);
        }

        public void Cleanup()
        {
            string path = SessionState.GetString(Startup, "");
            EditorSceneManager.playModeStartScene = path.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            SessionState.EraseString(Startup);
        }

        private CourseConfig Configure(EconomyConfig config)
        {
            var courses = AssetDatabase.LoadAssetAtPath<CourseConfig>("Assets/_Project/Config/CourseConfig.asset");
            _firstCourseId = courses.Courses[0].Id;
            _prefix = $"Golfie_Test_{System.Guid.NewGuid():N}_";
            var save = new PlayerPrefsSaveService(_prefix);
            ServiceProvider.Config = new ScriptableObjectConfigService(config, courses);
            ServiceProvider.Save = save;
            ServiceProvider.Settings = new SettingsService(save);
            ServiceProvider.Economy = new LocalEconomyService(config.Economy, courses.Courses, save);
            return courses;
        }

        private static readonly int[] ScheduleLengths = { 1, 17 };

        [UnityTest]
        public IEnumerator HomeCreatesOneTilePerGift([ValueSource(nameof(ScheduleLengths))] int count)
        {
            var config = ScriptableObject.CreateInstance<EconomyConfig>();
            try
            {
                using var asset = new SerializedObject(config);
                var gifts = asset.FindProperty("economy.dailyGifts");
                gifts.arraySize = count;
                for (int i = 0; i < count; i++)
                    gifts.GetArrayElementAtIndex(i).boxedValue = new Gift { Coins = i + 10 };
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
            var config = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Config/EconomyConfig.asset");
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

            var begin = economy.ExecuteAsync(config.Economy.RequestBegin(save.Load(SaveKeys.LastReceipt), course)).AsTask();
            yield return new WaitUntil(() => begin.IsCompleted);
            Assert.That(begin.GetAwaiter().GetResult().Status, Is.EqualTo(EconomyStatus.Applied));
            var claim = config.Economy.RequestWin(save.Load(SaveKeys.LastReceipt), remainingMoves: 1, coinPickups: 2, stickerBits: course.AvailableStickerBits);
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
            home.SendMessage("PreviewReward");
            Assert.That(popup.isActiveAndEnabled, Is.True);
            Assert.That(save.Load(SaveKeys.Coins), Is.EqualTo(160));
            popup.Close();

            labels.Single(x => x.name == "Coins").SendMessage("AddTenCoins");
            Assert.That(save.Load(SaveKeys.Coins), Is.EqualTo(170));
            Assert.That(save.Load(SaveKeys.LastReceipt), Is.EqualTo(last));
            yield return new WaitUntil(() => coins.text == "170" && !popup.isActiveAndEnabled,
                System.TimeSpan.FromSeconds(3), () => Assert.Fail("Wallet or popup failed to refresh."));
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

        private static T Field<T>(Component component, string name) where T : Object
        {
            using var serialized = new SerializedObject(component);
            return (T)serialized.FindProperty(name).objectReferenceValue;
        }

        [UnityTearDown]
        public IEnumerator CloseMap()
        {
            if (SceneManager.GetSceneByName("Game").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Game");
            ServiceProvider.Save = null;
            ServiceProvider.Settings = null;
            ServiceProvider.Economy = null;
            ServiceProvider.Config = null;
            if (_prefix == null)
                yield break;
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.LastReceipt.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.Coins.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.Diamonds.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.Experience.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.Stickers.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.Course(_firstCourseId).BestStars.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.DailyRewardLastDay.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.GiftDay.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.PlayerName.Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.Volume("Music").Name);
            PlayerPrefs.DeleteKey(_prefix + SaveKeys.Volume("SFX").Name);
            PlayerPrefs.Save();
        }
    }
}
