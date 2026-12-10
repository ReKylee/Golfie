using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Courses;

using Golfie.Save;
using Golfie.Services;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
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
        protected AssetReferenceT<EconomyConfig> ConfigReference { get; set; }
        protected SnapshotSave Save { get; private set; }

        protected CourseCatalog Configure(EconomyConfig config, CourseCatalog courses = null)
        {
            if (!courses)
                courses = AssetDatabase.LoadAssetAtPath<CourseCatalog>("Assets/_Project/Data/Config/CourseCatalog.asset");
            Save = new SnapshotSave(Golfie.Editor.Economy.EconomyResources.LoadDefinition());
            ServiceProvider.Save = Save;
            ServiceProvider.Settings = new Golfie.Services.SettingsService("test-" + Guid.NewGuid().ToString("N"));
            ServiceProvider.Economy = new EconomyService(config, courses, Save);
            return ServiceProvider.Economy.Courses;
        }

        protected static T Field<T>(Component component, string name) where T : Object
        {
            using var serialized = new SerializedObject(component);
            return (T)serialized.FindProperty(name).objectReferenceValue;
        }

        [UnityTearDown]
        public IEnumerator CloseMap()
        {
            if (SceneManager.GetSceneByName("Game").isLoaded)
                yield return SceneManager.UnloadSceneAsync("Game");
            ServiceProvider.Economy?.Dispose();
            ServiceProvider.Save?.Dispose();
            ServiceProvider.Iap?.Dispose();
            ServiceProvider.Save = null;
            ServiceProvider.Settings = null;
            ServiceProvider.Economy = null;
            ServiceProvider.Iap = null;
            if (ConfigReference?.IsValid() == true) ConfigReference.ReleaseAsset();
            ConfigReference = null;
        }

        // Fixed confirmed snapshots isolate presentation tests from the Cloud Code authority.
        protected sealed class SnapshotSave : ISaveService
        {
            private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);
            public string PlayerId => "ui-test-player";
            public SessionInfo Session { get; private set; }
            public long EstimatedServerUnixTime => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            public AttemptData ActiveAttempt => Load(SaveKeys.Attempt);
            public bool IsOnline { get; private set; } = true;
            public bool IsSyncing => false;
            public bool NeedsReview => !string.IsNullOrEmpty(SyncMessage);
            public bool HasOfflineAttempt => false;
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

            internal void Assign(EconomyDefinition definition)
            {
                Session = new SessionInfo
                {
                    Definition = definition,
                    ServerUnixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    AccountId = PlayerId,
                    ProfileKey = "ui-test-profile",
                    ConfigAssignmentHash = "ui-test-assignment"
                };
                SessionChanged?.Invoke();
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

            internal void AssignAttempt(AttemptData attempt) => _values[SaveKeys.Attempt.Name] = attempt;

            internal void PublishApplied(GameCommand command, CommandResult result) =>
                CommandsApplied?.Invoke(new[] { command }, new BatchResult
                {
                    Status = CommandStatus.Applied, Results = new[] { result }
                });

            public T Load<T>(SaveKey<T> key)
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

            public Task OpenSessionAsync() => Task.CompletedTask;
            public Task RefreshAsync() => Task.CompletedTask;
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
