using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Golfie.Contracts;
using Golfie.Economy.Tests;
using Golfie.Save;
using Golfie.Services;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Golfie.UI.Tests
{
    [Category("Integration")]
    public sealed class CourseMapTests : GameSceneFixture
    {
        public enum MapLoad { Replace, Disable, Unload, OfflineRestore }
        private static readonly MapLoad[] MapLoads = (MapLoad[])Enum.GetValues(typeof(MapLoad));
        private static readonly bool[] HiddenDuringAccountChange = { false, true };

        [UnityTest]
        public IEnumerator HomeBindsTheFirstBundledAreaWithoutCopyingItsCourses()
        {
            var config = ShippedConfig;
            string rulesBefore = JsonUtility.ToJson(config);
            var courses = Configure(config);
            var area = config.CourseCatalogs[0];
            Assert.That(courses.Area, Is.SameAs(area));
            Assert.That(courses.Count, Is.EqualTo(area.Courses.Length));
            for (int i = 0; i < courses.Count; i++)
                Assert.That(courses[i], Is.SameAs(area.Courses[i]));
            Assert.That(ServiceProvider.Economy.Definition, Is.SameAs(Save.Session.Definition));
            Assert.That(ServiceProvider.Economy.Courses, Is.SameAs(courses));
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);
            Assert.That(home.GetComponent<MapViewport>().Scroll.content, Is.SameAs(Field<CourseMap>(home.GetComponent<MapViewport>(), "defaultMap").Content));
            AssertPlayableHoles(home, 1);
            Assert.That(JsonUtility.ToJson(config), Is.EqualTo(rulesBefore));
        }

        [UnityTest]
        public IEnumerator UnfinishedRoundRecoveryRequiresConfirmationForTheSameAttempt()
        {
            var courses = Configure(ShippedConfig);
            Save.AssignAttempt(new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = "retired_course", RulesVersion = "original"
            });
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var notice = Object.FindAnyObjectByType<SyncNotice>();
            var review = Field<Button>(notice, "review");
            var confirm = Field<Button>(notice, "retry");
            var prompt = Field<TMP_Text>(notice, "message");
            Assert.That(review.gameObject.activeInHierarchy, Is.True);
            var beforeReview = prompt.text;
            Assert.That(beforeReview, Is.Not.Empty);
            review.onClick.Invoke();
            Assert.That(confirm.gameObject.activeInHierarchy, Is.True);
            Assert.That(prompt.text, Is.Not.Empty.And.Not.EqualTo(beforeReview));

            // Another device replaced the retired round with one still locked on this map.
            var replacement = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = courses[1].Id, RulesVersion = Save.Session.Definition.Version
            };
            Save.AssignAttempt(replacement);
            confirm.onClick.Invoke();
            Assert.That(Save.LastCommand, Is.Null);
            Assert.That(confirm.gameObject.activeSelf, Is.False);

            Save.SetPending(1);
            Assert.That(review.gameObject.activeSelf, Is.False, "An uncertain result must settle first.");
            Save.SetPending(0);
            review.onClick.Invoke();
            confirm.onClick.Invoke();
            Assert.That(Save.LastCommand.Kind, Is.EqualTo(CommandKind.Abandon));
            Assert.That(Save.LastCommand.AttemptId, Is.EqualTo(replacement.Id));
            Assert.That(Save.LastCommand.RulesVersion, Is.EqualTo(replacement.RulesVersion));
        }

        [UnityTest]
        public IEnumerator ARemovedCourseCannotStartBeforeTheMapHidesItsSlot()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);

            var original = ServiceProvider.Economy.Courses.Area;
            Save.Confirm((SaveKeys.BestStars(original.Courses[0].Id), 1));
            yield return null;
            AssertPlayableHoles(home, 2);
            Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("Hole 2"));
            var assigned = Golfie.Editor.Economy.EconomyResources.ReadBundledDefinition();
            assigned.CourseCatalogs = new[]
            {
                new CourseCatalogDefinition
                {
                    Id = original.Id, MapPrefabAddress = original.MapPrefabAddress,
                    Courses = original.Courses.Take(1).ToArray()
                },
                new CourseCatalogDefinition
                {
                    Id = "other", MapPrefabAddress = original.MapPrefabAddress,
                    Courses = original.Courses.Skip(1).ToArray()
                }
            };
            Save.Assign(assigned, new() { ["courses_other"] = Save.EstimatedServerUnixTime + 60 });
            home.PlayLevel(1);
            Assert.That(home.IsReady, Is.True, "A click before LateUpdate must not choose a removed course.");
            yield return null;
            var map = home.GetComponent<MapViewport>().Scroll.content.GetComponent<CourseMap>();
            for (int i = 0; i < map.Count; i++)
            {
                var node = map[i];
                Assert.That(node.gameObject.activeSelf, Is.EqualTo(i == 0));
                if (i > 0) Assert.That(node.Course, Is.Null);
            }
            Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("Hole 1"));

            var other = home.GetComponentsInChildren<Button>().Single(button => button.name == "Next area");
            Save.SetOnline(false);
            other.onClick.Invoke();
            yield return WaitForHome(home);
            Assert.That(map[0].Course, Is.SameAs(original.Courses[1]));
            Assert.That(map[0].CanPlay, Is.True, "The previous area satisfies this prerequisite.");

            Save.AdvanceTime(60);
            yield return null;
            Assert.That(other.gameObject.activeSelf, Is.False);
            Assert.That(map[0].Course, Is.SameAs(original.Courses[0]));
        }

        [UnityTest]
        public IEnumerator AnUnrefreshedButtonCannotSelectItsReplacementCourse()
        {
            var courses = Configure(ShippedConfig);
            Save.Confirm((SaveKeys.BestStars(courses[0].Id), 1));
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);
            var map = home.GetComponent<MapViewport>().Scroll.content.GetComponent<CourseMap>();
            var previous = Save.Session.Definition;
            var updated = courses.Area.Courses.ToArray();
            (updated[0], updated[1]) = (updated[1], updated[0]);
            var replacement = new CourseCatalogDefinition
            {
                Id = courses.Id, MapPrefabAddress = courses.Area.MapPrefabAddress, Courses = updated
            };
            var assigned = Golfie.Editor.Economy.EconomyResources.ReadBundledDefinition();
            assigned.CourseCatalogs = new[] { replacement };
            Save.Assign(assigned);

            map[0].GetComponent<Button>().onClick.Invoke();
            Assert.That(map[0].Course, Is.SameAs(updated[0]));
            Assert.That(courses.IndexOf(updated[0].Id), Is.Zero);
            Assert.That(previous.Courses[updated[0].Id].Slot, Is.EqualTo(1));
            Assert.That(map[0].CanPlay, Is.True);
            Assert.That(home.IsReady, Is.True, "The previous slot's click must not start the new course.");
        }

        [UnityTest]
        public IEnumerator AccountReplacementBlocksTheRetainedMapUntilSceneReload(
            [ValueSource(nameof(HiddenDuringAccountChange))] bool hidden)
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);
            var scroll = home.GetComponent<MapViewport>().Scroll;
            var previousMap = scroll.content.GetComponent<CourseMap>();
            var previousSave = Save;
            var previousEconomy = PlayerEconomy;
            if (hidden) home.enabled = false;

            try
            {
                var courses = Configure(ShippedConfig);
                Save.Confirm((SaveKeys.BestStars(courses[0].Id), 2));
                var lastCommand = Save.LastCommand;
                Assert.That(home.IsReady, Is.False, "The prior account's Home must reject input immediately.");
                previousMap[0].GetComponent<Button>().onClick.Invoke();
                home.PlayNext();
                Assert.That(Save.LastCommand, Is.EqualTo(lastCommand));

                if (!hidden) home.enabled = false;
                home.enabled = true;
                Assert.That(home.IsReady, Is.False);
                Assert.That(scroll.content, Is.Null);
                Assert.That(previousMap.gameObject.activeSelf, Is.False);
                yield return null;
                Assert.That(previousMap.gameObject.activeSelf, Is.False);

                yield return SceneManager.UnloadSceneAsync("Game");
                yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
                var replacement = Object.FindAnyObjectByType<HomeScreen>();
                yield return WaitForHome(replacement);
                Assert.That(replacement, Is.Not.SameAs(home));
                Assert.That(Field<TMP_Text>(replacement, "playLabel").text, Is.EqualTo("Hole 2"));
                AssertPlayableHoles(replacement, 2);
                Assert.That(replacement.GetComponentsInChildren<CourseMap>(true), Has.Length.EqualTo(1));
            }
            finally
            {
                previousEconomy.Dispose();
                previousSave.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator DisablingHomeCancelsItsMapShotAndReusesTheMap()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);
            var map = home.GetComponent<MapViewport>().Scroll.content.GetComponent<CourseMap>();
            var ball = Field<RectTransform>(map, "ball");
            var shadow = Field<RectTransform>(map, "ballShadow");
            Vector3 origin = map.Content.InverseTransformPoint(map.HoleAt(-1).position);
            foreach (bool duringSink in new[] { false, true })
            {
                home.PlayLevel(0);
                float deadline = Time.realtimeSinceStartup + 3f;
                while ((!ball.gameObject.activeSelf ||
                        (duringSink ? ball.localScale.y >= 0.99f : ball.localScale.y <= 1.01f)) &&
                       Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(ball.gameObject.activeSelf, Is.True);
                Assert.That(duringSink ? ball.localScale.y < 0.99f : ball.localScale.y > 1.01f, Is.True);

                home.enabled = false;
                yield return new WaitForSeconds(0.2f);
                Assert.That(ball.gameObject.activeSelf || shadow.gameObject.activeSelf, Is.False);
                Assert.That(Vector3.Distance(ball.localPosition, origin), Is.LessThan(0.001f));
                Assert.That(Vector3.Distance(shadow.localPosition, origin), Is.LessThan(0.001f));
                Assert.That(ball.localScale, Is.EqualTo(Vector3.one));
                Assert.That(shadow.localScale, Is.EqualTo(Vector3.one));
                Assert.That(Quaternion.Angle(ball.localRotation, Quaternion.identity), Is.LessThan(0.001f));
                Assert.That(map.gameObject.activeInHierarchy, Is.True, "Disabling only Home must still cancel the map's shot.");
                home.enabled = true;
                yield return WaitForHome(home);
                Assert.That(home.GetComponent<MapViewport>().Scroll.content, Is.SameAs(map.Content));
                Assert.That(home.GetComponentsInChildren<CourseMap>(true), Has.Length.EqualTo(1));
            }
        }

        [UnityTest]
        public IEnumerator MapShotFinishesAtTheCourseHole()
        {
            Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);
            var map = home.GetComponent<MapViewport>().Scroll.content.GetComponent<CourseMap>();
            var ball = Field<RectTransform>(map, "ball");
            var shadow = Field<RectTransform>(map, "ballShadow");
            Vector3 destination = map.Content.InverseTransformPoint(map.HoleAt(0).position);
            home.PlayLevel(0);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!ball.gameObject.activeSelf && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ball.gameObject.activeSelf, Is.True);
            while (ball.gameObject.activeSelf && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ball.gameObject.activeSelf || shadow.gameObject.activeSelf, Is.False);
            Assert.That(Vector3.Distance(ball.localPosition, destination + Vector3.down * 5f), Is.LessThan(0.001f));
            Assert.That(ball.localScale, Is.EqualTo(new Vector3(0.5f, 0.25f, 1f)));
        }

        [Test]
        public void ShorterEventSharingTheEmbeddedMapDoesNotRequireABundleOnRestore()
        {
            var restored = ShippedConfig;
            var home = restored.CourseCatalogs[0];
            var bundled = new EconomyDefinition
            {
                ShopCatalogs = restored.ShopCatalogs,
                CourseCatalogs = new[] { home, new CourseCatalogDefinition
                {
                    Id = "event", MapPrefabAddress = home.MapPrefabAddress,
                    Courses = new[] { new CourseDefinition { Id = "event_01" } }
                } }
            };
            using var content = new AddressableContent(bundled, CourseMap.ValidatePrefab);
            var install = content.PrepareAsync(restored, new Dictionary<string, int>(), allowDownload: false);
            Assert.That(install.IsCompletedSuccessfully, Is.True, install.Exception?.Message);
        }

        [UnityTest]
        public IEnumerator PendingMapRespectsHomeLifetime([ValueSource(nameof(MapLoads))] MapLoad action)
        {
            var courses = Configure(ShippedConfig);
            var area = courses.Area;
            var prefab = MapPrefab;
            yield return Addressables.InitializeAsync();
            string address = "test_map_" + Guid.NewGuid().ToString("N");
            var provider = new DeferredMapProvider();
            var locator = new ResourceLocationMap(address, 1);
            locator.Add(address, new ResourceLocationBase(address, address, provider.ProviderId, typeof(GameObject)) { Data = provider });
            Addressables.ResourceManager.ResourceProviders.Add(provider);
            Addressables.AddResourceLocator(locator);
            try
            {
                var assigned = Golfie.Editor.Economy.EconomyResources.LoadDefinition();
                assigned.CourseCatalogs.Single(value => value.Id == courses.Id).MapPrefabAddress = address;
                if (action == MapLoad.OfflineRestore)
                {
                    var restore = ServiceProvider.Content.PrepareAsync(assigned, new Dictionary<string, int>(),
                        allowDownload: false);
                    yield return new WaitUntil(() => restore.IsCompleted || provider.Waiting);
                    Assert.That(provider.Waiting, Is.False, "Restore must never start a remote bundle download.");
                    Assert.That(restore.Exception?.GetBaseException(), Is.InstanceOf<InvalidOperationException>());
                    Assert.That(courses.Area, Is.SameAs(area));
                    yield break;
                }
                if (action != MapLoad.Replace) Save.Assign(assigned);
                yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
                var home = Object.FindAnyObjectByType<HomeScreen>();
                var scroll = home.GetComponent<MapViewport>().Scroll;
                var previous = scroll.content;
                if (action == MapLoad.Replace)
                {
                    yield return WaitForHome(home);
                    Save.Assign(assigned);
                    previous.GetComponent<CourseMap>()[0].GetComponent<Button>().onClick.Invoke();
                }

                float deadline = Time.realtimeSinceStartup + 5f;
                while (!provider.Waiting && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(provider.Waiting, Is.True);
                Assert.That(home.IsReady, Is.False);
                if (action == MapLoad.Replace)
                {
                    Assert.That(scroll.content, Is.SameAs(previous));
                    Assert.That(previous.gameObject.activeInHierarchy, Is.True);
                    Assert.That(Field<TMP_Text>(home, "playLabel").text, Is.EqualTo("Hole 1"));
                    home.PlayNext();
                    Assert.That(Field<Image>(home.GetComponent<MapTransition>(), "iris").gameObject.activeSelf, Is.False);
                }
                else if (action == MapLoad.Unload) yield return SceneManager.UnloadSceneAsync("Game");
                else home.enabled = false;
                provider.Complete(prefab);

                if (action != MapLoad.Unload)
                {
                    deadline = Time.realtimeSinceStartup + 5f;
                    while (scroll.content == previous && Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(scroll.content, Is.Not.Null.And.Not.SameAs(previous));
                    var instance = scroll.content.GetComponent<CourseMap>();
                    var authored = prefab.GetComponent<CourseMap>();
                    Assert.That(instance.Content.sizeDelta, Is.EqualTo(authored.Content.sizeDelta));
                    Assert.That(instance.Content.pivot, Is.EqualTo(authored.Content.pivot));
                    for (int i = 0; i < instance.Count; i++)
                        Assert.That(instance[i].transform.localPosition, Is.EqualTo(authored[i].transform.localPosition));
                    if (action == MapLoad.Disable)
                    {
                        Assert.That(home.IsReady, Is.False);
                        home.enabled = true;
                    }
                    else Assert.That(previous.gameObject.activeSelf, Is.False);
                    yield return WaitForHome(home);
                    Assert.That(scroll.content, Is.SameAs(instance.Content));
                    AssertPlayableHoles(home, 1);
                    if (action == MapLoad.Replace)
                    {
                        Save.Assign(Golfie.Editor.Economy.EconomyResources.LoadDefinition());
                        yield return null;
                        Assert.That(scroll.content, Is.SameAs(previous));
                        AssertPlayableHoles(home, 1);
                    }
                    yield return SceneManager.UnloadSceneAsync("Game");
                }

                deadline = Time.realtimeSinceStartup + 5f;
                while (provider.Releases == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(provider.Releases, Is.EqualTo(1));
                yield return null;
                Assert.That(!Object.FindAnyObjectByType<CourseMap>(FindObjectsInactive.Include), Is.True,
                    "A completion after scene teardown must release its instance.");
            }
            finally
            {
                if (provider.Waiting) provider.Complete(prefab);
                Addressables.RemoveResourceLocator(locator);
                Addressables.ResourceManager.ResourceProviders.Remove(provider);
            }
        }

        private sealed class DeferredMapProvider : ResourceProviderBase, ILocationSizeData
        {
            // Addressables caches its provider by ID across test cases.
            public override string ProviderId { get; } = Guid.NewGuid().ToString("N");
            private ProvideHandle _pending;
            internal bool Waiting { get; private set; }
            internal int Releases { get; private set; }

            public long ComputeSize(IResourceLocation location, UnityEngine.ResourceManagement.ResourceManager manager) => 1;

            public override void Provide(ProvideHandle handle)
            {
                _pending = handle;
                Waiting = true;
            }

            internal void Complete(GameObject prefab)
            {
                Waiting = false;
                _pending.Complete(prefab, true, null);
            }

            public override void Release(IResourceLocation location, object value) => Releases++;
        }

        [UnityTest]
        public IEnumerator AssignmentAndProgressShareOneMapRefreshWhileShowUpdatesItsFocusImmediately()
        {
            var courses = Configure(ShippedConfig);
            yield return SceneManager.LoadSceneAsync("Game", LoadSceneMode.Additive);
            var home = Object.FindAnyObjectByType<HomeScreen>();
            yield return WaitForHome(home);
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
            yield return WaitForHome(home);
            Assert.That(starReads, Is.EqualTo(revealReads));
        }
    }
}
