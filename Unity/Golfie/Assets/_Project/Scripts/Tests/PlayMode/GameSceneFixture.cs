using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Courses;
using Golfie.Save;
using Golfie.Services;
using Golfie.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Golfie.Economy.Tests
{
    public sealed class GameSceneStartup : IPrebuildSetup, IPostBuildCleanup
    {
        private const string Startup = "Golfie.Tests.Startup";

        // The test fixture supplies account data; Bootstrap must not open the player's account.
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
    }

    [PrebuildSetup(typeof(GameSceneStartup)), PostBuildCleanup(typeof(GameSceneStartup))]
    public abstract class GameSceneFixture
    {
        protected static EconomyDefinition ShippedConfig =>
            Golfie.Editor.Economy.EconomyResources.LoadDefinition();
        protected static GameObject MapPrefab =>
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/UI/Map/CoreMap.prefab");

        protected SnapshotSave Save { get; private set; }
        internal static IPlayerEconomy PlayerEconomy => (IPlayerEconomy)ServiceProvider.Economy;

        protected CourseNavigation Configure(EconomyDefinition config)
        {
            Save = new SnapshotSave(config);
            ServiceProvider.Content?.Dispose();
            Bind(config, Save, new AddressableContent(config, CourseMap.ValidatePrefab));
            return ServiceProvider.Economy.Courses;
        }

        internal static void Bind(EconomyDefinition config, ISaveService save, IContentService content)
        {
            ServiceProvider.Content = content;
            ServiceProvider.Save = save;
            ServiceProvider.Settings = new FixtureSettings();
            ServiceProvider.Economy = new EconomyService(config, save);
        }

        internal static T Field<T>(Component component, string name) where T : Object
        {
            using var serialized = new SerializedObject(component);
            return (T)serialized.FindProperty(name).objectReferenceValue;
        }

        protected static IEnumerator WaitForHome(HomeScreen home)
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!home.IsReady && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(home.IsReady, Is.True);
        }

        protected static void AssertPlayableHoles(HomeScreen home, int unlocked)
        {
            var map = home.GetComponent<MapViewport>().Scroll.content.GetComponent<CourseMap>();
            var courses = ServiceProvider.Economy.Courses;
            Assert.That(map.Count, Is.EqualTo(courses.Count));
            for (int i = 0; i < map.Count; i++)
            {
                var node = map[i];
                Assert.That(node.Course, Is.SameAs(courses[i]));
                Assert.That(Field<TMP_Text>(node, "number").text, Is.EqualTo($"Hole {i + 1}"));
                Assert.That(node.GetComponent<Button>().IsInteractable(), Is.EqualTo(i < unlocked), $"Hole {i + 1}");
            }
        }

        [UnityTearDown]
        public IEnumerator CloseMap()
        {
            if (SceneManager.GetSceneByName("Game").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Game");
            var content = ServiceProvider.Content;
            Unbind();
            Save?.Dispose();
            content?.Dispose();
        }

        internal static void Unbind()
        {
            PlayerEconomy?.Dispose();
            ServiceProvider.Save = null;
            ServiceProvider.Settings = null;
            ServiceProvider.Economy = null;
            ServiceProvider.Iap = null;
            ServiceProvider.Content = null;
        }

        private sealed class FixtureSettings : ISettingsService
        {
            public AgeGroup Age { get; set; } = AgeGroup.Adult;
            public string NextPracticeCourse { get; set; }
            public event Action AgeChanged { add { } remove { } }
            public string ActivePlayer { get; set; }
            public bool DoNotSell { get; set; } = true;
            public void RestoreVolumes(UnityEngine.Audio.AudioMixer mixer) { }
            public float GetVolume(UnityEngine.Audio.AudioMixerGroup group) => 1f;
            public void SetVolume(UnityEngine.Audio.AudioMixerGroup group, float volume) { }
            public bool GetAnalyticsConsent(string playerId) => false;
            public void SetAnalyticsConsent(string playerId, bool enabled) { }
            public void Flush() { }
        }

        // Fixed confirmed snapshots isolate presentation tests from the Cloud Code authority.
        protected sealed class SnapshotSave : ISaveService
        {
            private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);
            public SessionInfo Session { get; private set; }
            public long EstimatedServerUnixTime { get; private set; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            internal void AdvanceTime(long seconds)
            {
                EstimatedServerUnixTime += seconds;
                PlayerEconomy.NotifyWindowChanged();
            }
            public string PlayerId => Session?.AccountId;
            public AttemptData ActiveAttempt { get; private set; }
            public bool CanBeginOffline(string courseId) => false;
            internal CommandResult PendingGift { get; set; }
            public CommandResult TakeGift()
            {
                var gift = PendingGift;
                PendingGift = null;
                return gift;
            }
            public bool IsOnline { get; private set; } = true;
            public bool IsSyncing => false;
            public bool NeedsReview => !string.IsNullOrEmpty(SyncMessage);
            public bool HasOfflineAttempt => false;
            public bool CanDiscardPending => NeedsReview && PendingCount > 0;
            public int PendingCount { get; private set; }
            public string SyncMessage { get; private set; } = string.Empty;
            public GameCommand LastCommand { get; private set; }
            internal CommandStatus SubmitStatus { get; set; } = CommandStatus.Rejected;
            internal Action<string> ReadObserved { get; set; }
            public event Action ProgressChanged;
            public event Action SessionChanged;
            public event Action StatusChanged;
            public event Action<GameCommand[], BatchResult> CommandsApplied;

            internal SnapshotSave(EconomyDefinition definition) => Assign(definition);

            internal void Assign(EconomyDefinition definition, Dictionary<string, long> deadlines = null)
            {
                Session = new SessionInfo
                {
                    Definition = definition,
                    Deadlines = deadlines,
                    ServerUnixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    AccountId = "ui-test-player",
                    ProfileKey = "ui-test-profile",
                    ConfigAssignmentHash = "ui-test-assignment"
                };
                SessionChanged?.Invoke();
            }

            internal void UsePracticeMode()
            {
                Session = null;
                IsOnline = false;
                SessionChanged?.Invoke();
                StatusChanged?.Invoke();
            }

            internal void SetOnline(bool online)
            {
                IsOnline = online;
                StatusChanged?.Invoke();
            }

            internal void SetPending(int count, string review = null)
            {
                PendingCount = count;
                SyncMessage = review ?? string.Empty;
                StatusChanged?.Invoke();
            }

            internal void Confirm(params (SaveKey<int> Key, int Value)[] values)
            {
                foreach (var value in values) _values[value.Key.Name] = value.Value;
                _values[SaveKeys.Revision.Name] = Load(SaveKeys.Revision) + 1;
                ProgressChanged?.Invoke();
            }

            internal void AssignAttempt(AttemptData attempt) => ActiveAttempt = attempt;

            internal void PublishApplied(GameCommand command, CommandResult result) =>
                CommandsApplied?.Invoke(new[] { command }, new BatchResult
                {
                    Status = CommandStatus.Applied, Results = new[] { result }
                });

            public int Load(SaveKey<int> key) => Read(key);
            public long Load(SaveKey<long> key) => Read(key);

            private T Read<T>(SaveKey<T> key)
            {
                ReadObserved?.Invoke(key.Name);
                return _values.TryGetValue(key.Name, out var value) ? (T)value : key.DefaultValue;
            }

            public Task<CommandResult> SubmitAsync(GameCommand command)
            {
                LastCommand = command;
                return Task.FromResult(new CommandResult
                {
                    Id = command.Id, Status = SubmitStatus,
                    Reason = "The UI fixture does not execute economy commands."
                });
            }

            public Task FlushAsync() => Task.CompletedTask;
            public Task<CommandResult> BeginOfflineAsync(string courseId) =>
                Task.FromResult(new CommandResult { Status = CommandStatus.Rejected });
            public Task<CommandResult> CompleteOfflineAsync(GameCommand command) =>
                Task.FromResult(new CommandResult { Status = CommandStatus.Rejected });
            public Task<CommandResult> AbandonOfflineAsync() =>
                Task.FromResult(new CommandResult { Status = CommandStatus.Rejected });
            public Task DiscardPendingAsync() => Task.CompletedTask;
            public void Dispose() => _values.Clear();
        }
    }
}
