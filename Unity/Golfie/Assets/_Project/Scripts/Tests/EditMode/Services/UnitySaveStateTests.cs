using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Economy.Tests;
using NUnit.Framework;

namespace Golfie.Save.Tests
{
    [Category("Integration")]
    public sealed class UnitySaveStateTests
    {
        private const string Environment = "local-state-test";
        private const string Player = "state-test-player";
        private string _directory, _path;
        private UnitySaveService _save;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "Golfie-SaveState-" + Guid.NewGuid().ToString("N"));
            _path = Path.Combine(_directory, "cloudsave-v6",
                RequestFingerprint.AccountId(Environment + "/" + Player) + ".json");
        }

        [TearDown]
        public void TearDown()
        {
            _save?.Dispose();
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [TestCase(-365)]
        [TestCase(365)]
        public async Task RestartDoesNotTreatCachedServerTimeAsCurrent(int cachedDays)
        {
            var data = Data();
            data.Session.ServerUnixTime = DateTimeOffset.UtcNow.AddDays(cachedDays).ToUnixTimeSeconds();
            data.Write(_path);
            _save = await CreateSaveAsync();

            long before = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long estimate = _save.EstimatedServerUnixTime;
            long after = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            Assert.That(estimate, Is.InRange(before, after));
            Assert.That(estimate, Is.Not.EqualTo(_save.Session.ServerUnixTime));
        }

        [Test]
        public async Task OfflineAbandonReportsRejectionUntilItCanCommit()
        {
            var data = Data();
            data.LocalPermitId = Guid.NewGuid().ToString("N");
            data.LocalAttempt = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = data.Session.Definition.CourseCatalogs[0].Courses[0].Id,
                RulesVersion = data.Session.Definition.Version
            };
            data.Write(_path);
            _save = await CreateSaveAsync();
            _save.SetSuspended(true);

            Assert.That((await _save.AbandonOfflineAsync()).Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(PlayerSave.Read(_path, Environment, Player).LocalAttempt.Id, Is.EqualTo(data.LocalAttempt.Id));

            _save.SetSuspended(false);
            Assert.That((await _save.AbandonOfflineAsync()).Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(_save.ActiveAttempt, Is.Null);
            Assert.That(PlayerSave.Read(_path, Environment, Player).LocalAttempt, Is.Null);
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public async Task InvalidSessionAdoptionCannotReplaceLiveOrDurableUncertainState(bool retained, bool incomplete)
        {
            var data = PlayerSaveTests.State();
            data.PlayerId = Player;
            data.Environment = Environment;
            data.Session.ProfileKey = "test-project/" + Environment + "/" + Player;
            data.Session.AccountId = RequestFingerprint.AccountId(data.Session.ProfileKey);
            data.Write(_path);
            string durable = File.ReadAllText(_path);
            _save = await CreateSaveAsync();
            var previousSession = _save.Session;
            var candidate = data.Clone();
            candidate.Session = PlayerSave.Copy(data.Session);
            var invalid = candidate.Session.Definition;
            if (retained)
            {
                invalid = PlayerSave.Copy(data.Session).Definition;
                invalid.Version = invalid.Manifest.Version = 2;
                candidate.Session.RetainedDefinitions = new[] { invalid };
            }
            if (incomplete) invalid.Progression.Ranks = null;
            else invalid.Progression.InitialRequirement = 0;
            candidate.Values[SaveKeys.Coins.Name] = 999;

            // Exercise the real durable-before-publish boundary without a network or a substitute service.
            var error = await FailureAsync<InvalidDataException>(CommitAsync(next => next.Session = candidate.Session,
                candidate.Values, candidate.Attempt, candidate.Offline));

            if (!incomplete) Assert.That(error.InnerException, Is.InstanceOf<ArgumentException>());
            Assert.That(_save.Session, Is.SameAs(previousSession));
            Assert.That(_save.Load(SaveKeys.Coins), Is.EqualTo(100));
            Assert.That(_save.PendingCount, Is.EqualTo(1));
            Assert.That(File.ReadAllText(_path), Is.EqualTo(durable));
            Assert.That(PlayerSave.Read(_path, Environment, Player).InFlight.BatchId, Is.EqualTo(data.InFlight.BatchId));
        }

        [Test]
        public async Task ReplacedServerPermitKeepsLocalCourseAndClaimBoundToOriginalVersion()
        {
            var data = Data();
            int originalVersion = data.Session.Definition.Version;
            string courseId = data.Session.Definition.CourseCatalogs[0].Courses[0].Id;
            int originalMoves = data.Session.Definition.CourseCatalogs[0].Courses[0].MoveLimit;
            string permitId = Guid.NewGuid().ToString("N");
            data.LocalPermitId = permitId;
            data.LocalSlot = 2;
            data.LocalAttempt = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = courseId, RulesVersion = originalVersion
            };
            data.Offline = new OfflinePermit
            {
                Id = permitId, RulesVersion = originalVersion, Capacity = 6,
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()
            };
            data.Write(_path);
            _save = await CreateSaveAsync();

            var incoming = PlayerSave.Copy(data.Session);
            incoming.Definition.Version = incoming.Definition.Manifest.Version = originalVersion + 1;
            incoming.Definition.CourseCatalogs[0].Courses[0].MoveLimit = originalMoves + 5;
            incoming.RetainedDefinitions = Array.Empty<EconomyDefinition>();
            data.RetainLocalDefinitions(incoming);
            var candidate = data.Clone();
            candidate.Session = incoming;
            candidate.Offline = new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), RulesVersion = originalVersion + 1, Capacity = 6,
                ExpiresAt = data.Offline.ExpiresAt
            };
            await CommitAsync(next => next.Session = candidate.Session,
                candidate.Values, candidate.Attempt, candidate.Offline);

            var config = UnityEngine.ScriptableObject.CreateInstance<Golfie.Economy.EconomyConfig>();
            try
            {
                config.SetDefinitions(_save.Session.Definition, _save.Session.RetainedDefinitions);
                Assert.That(config.FindCourse(courseId, originalVersion).MoveLimit, Is.EqualTo(originalMoves));
                Assert.That(config.FindCourse(courseId).MoveLimit, Is.EqualTo(originalMoves + 5));
            }
            finally { UnityEngine.Object.DestroyImmediate(config); }

            var result = await _save.CompleteOfflineAsync(new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Win,
                AttemptId = data.LocalAttempt.Id, CourseId = courseId, RulesVersion = originalVersion,
                RemainingMoves = 1
            });
            Assert.That(result.Status, Is.EqualTo(CommandStatus.Pending));
            var durable = PlayerSave.Read(_path, Environment, Player);
            Assert.That(durable.Pending[0].AttemptId, Is.EqualTo(permitId));
            Assert.That(durable.Pending[0].OfflineSlot, Is.EqualTo(2));
            Assert.That(durable.Pending[0].RulesVersion, Is.EqualTo(originalVersion));
            Assert.That(durable.Offline.Id, Is.EqualTo(candidate.Offline.Id));
            Assert.That(durable.Offline.Id, Is.Not.EqualTo(permitId));
            Assert.That(_save.Load(SaveKeys.Coins), Is.Zero, "Only the server may accept this old-permit claim.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task UnresolvedOnlineBeginCannotStartAnOfflineRound(bool inFlight)
        {
            var data = Data();
            string courseId = data.Session.Definition.CourseCatalogs[0].Courses[0].Id;
            var begin = new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Begin,
                CourseId = courseId, RulesVersion = data.Session.Definition.Version
            };
            data.Offline = new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), RulesVersion = begin.RulesVersion, Capacity = 6,
                ExpiresAt = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()
            };
            data.Pending.Add(begin);
            if (inFlight)
                data.InFlight = new ExecuteBatchRequest
                {
                    BatchId = Guid.NewGuid().ToString("N"), ExpectedRevision = data.Revision,
                    Commands = new[] { PlayerSave.Copy(begin) }
                };
            data.Write(_path);
            string durable = File.ReadAllText(_path);
            _save = await CreateSaveAsync();

            var result = await _save.BeginOfflineAsync(courseId);

            Assert.That(result.Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(_save.ActiveAttempt, Is.Null);
            Assert.That(_save.HasOfflineAttempt, Is.False);
            Assert.That(_save.PendingCount, Is.EqualTo(1));
            Assert.That(File.ReadAllText(_path), Is.EqualTo(durable),
                "A rejected offline start must not consume a slot or discard the uncertain online start.");
            var restored = PlayerSave.Read(_path, Environment, Player);
            Assert.That(restored.Pending[0].Id, Is.EqualTo(begin.Id));
            Assert.That(restored.InFlight?.BatchId, Is.EqualTo(data.InFlight?.BatchId));
        }

        [TestCase(CommandKind.Win, 0)]
        [TestCase(CommandKind.OfflineWin, 1)]
        public async Task PendingResultsStillAllowTheNextOfflineRound(CommandKind kind, int expectedSlot)
        {
            var data = Data();
            string courseId = data.Session.Definition.CourseCatalogs[0].Courses[0].Id;
            data.Offline = new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), RulesVersion = data.Session.Definition.Version,
                Capacity = 6, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()
            };
            if (kind == CommandKind.Win)
                data.Attempt = new AttemptData
                {
                    Id = Guid.NewGuid().ToString("N"), CourseId = courseId,
                    RulesVersion = data.Session.Definition.Version
                };
            var pending = new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = kind, CourseId = courseId,
                RulesVersion = data.Session.Definition.Version,
                AttemptId = data.Attempt?.Id ?? data.Offline.Id, OfflineSlot = 0
            };
            data.Pending.Add(pending);
            data.InFlight = new ExecuteBatchRequest
            {
                BatchId = Guid.NewGuid().ToString("N"), ExpectedRevision = data.Revision,
                Commands = new[] { PlayerSave.Copy(pending) }
            };
            data.Write(_path);
            _save = await CreateSaveAsync();

            var result = await _save.BeginOfflineAsync(courseId);

            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(_save.HasOfflineAttempt, Is.True);
            Assert.That(_save.ActiveAttempt.CourseId, Is.EqualTo(courseId));
            Assert.That(_save.PendingCount, Is.EqualTo(1));
            Assert.That(_save.Load(SaveKeys.Coins), Is.Zero, "Pending rewards remain unspendable.");
            var restored = PlayerSave.Read(_path, Environment, Player);
            Assert.That(restored.LocalPermitId, Is.EqualTo(data.Offline.Id));
            Assert.That(restored.LocalSlot, Is.EqualTo(expectedSlot));
            Assert.That(restored.Offline.NextSlot, Is.Zero, "Only an accepted server claim advances the permit.");
            Assert.That(restored.Pending[0].Id, Is.EqualTo(pending.Id));
            Assert.That(restored.InFlight.BatchId, Is.EqualTo(data.InFlight.BatchId));
        }

        [Test]
        public async Task CommitPreparesOnAWorkerAndPublishesOnTheCallerContext()
        {
            var data = Data();
            data.Write(_path);
            _save = await CreateSaveAsync();
            int callerThread = Thread.CurrentThread.ManagedThreadId;
            var paused = await PauseBeforeAdoptionAsync(next => next.Values[SaveKeys.Coins.Name] = 25);
            try
            {
                Assert.That(paused.WorkerThread, Is.Not.EqualTo(callerThread));
                Assert.That(paused.Operation.IsCompleted, Is.False);
                Assert.That(_save.Load(SaveKeys.Coins), Is.Zero,
                    "The worker must not publish its candidate into the live service.");
                Assert.That(PlayerSave.Read(_path, Environment, Player).Values[SaveKeys.Coins.Name], Is.EqualTo(25));
            }
            finally { paused.Context.Run(); }
            await paused.Operation;

            Assert.That(_save.Load(SaveKeys.Coins), Is.EqualTo(25));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public async Task LifecycleChangePreservesCompletedWriteWithoutPublishingEvents(bool dispose, bool prepareBatch)
        {
            var data = Data();
            data.Write(_path);
            _save = await CreateSaveAsync();
            int progress = 0, sessions = 0, status = 0;
            _save.ProgressChanged += () => progress++;
            _save.SessionChanged += () => sessions++;
            _save.StatusChanged += () => status++;
            var command = new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.OfflineWin,
                CourseId = data.Session.Definition.CourseCatalogs[0].Courses[0].Id,
                RulesVersion = data.Session.Definition.Version, AttemptId = Guid.NewGuid().ToString("N")
            };
            var paused = await PauseBeforeAdoptionAsync(next =>
            {
                next.Pending.Add(PlayerSave.Copy(command));
                if (prepareBatch) next.PrepareBatch();
            });
            if (dispose) _save.Dispose();
            else _save.SetSuspended(true);
            paused.Context.Run();
            if (dispose) await FailureAsync<ObjectDisposedException>(paused.Operation);
            else await FailureAsync<InvalidOperationException>(paused.Operation);

            var durable = PlayerSave.Read(_path, Environment, Player);
            Assert.That(durable.Pending.Count, Is.EqualTo(1));
            Assert.That(durable.Pending[0].Id, Is.EqualTo(command.Id));
            Assert.That(durable.InFlight != null, Is.EqualTo(prepareBatch));
            if (prepareBatch)
                Assert.That(durable.InFlight.Commands[0].Id, Is.EqualTo(command.Id));
            Assert.That(_save.PendingCount, Is.EqualTo(dispose ? 0 : 1));
            Assert.That(progress + sessions, Is.Zero);
            Assert.That(status, Is.EqualTo(dispose ? 0 : 1),
                "Only the explicit suspension transition may notify before resume.");

            _save.SetSuspended(false);
            Assert.That(progress, Is.EqualTo(dispose ? 0 : 1));
            Assert.That(sessions, Is.EqualTo(dispose ? 0 : 1));
            Assert.That(status, Is.EqualTo(dispose ? 0 : 2));
            _save.SetSuspended(false);
            Assert.That(progress, Is.EqualTo(dispose ? 0 : 1), "Resume must not publish the same change twice.");
        }

        [Test]
        public async Task OfflineSuccessIsDurableBeforeNotificationAndKeepsTheGateUntilCompletion()
        {
            var data = Data();
            string courseId = data.Session.Definition.CourseCatalogs[0].Courses[0].Id;
            data.Offline = new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), RulesVersion = data.Session.Definition.Version,
                Capacity = 6, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()
            };
            data.Write(_path);
            _save = await CreateSaveAsync();
            int callerThread = Thread.CurrentThread.ManagedThreadId;
            int notifications = 0;
            _save.ProgressChanged += () =>
            {
                notifications++;
                Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(callerThread));
                Assert.That(_save.IsSyncing, Is.True);
                var durable = PlayerSave.Read(_path, Environment, Player);
                Assert.That(durable.LocalAttempt.Id, Is.EqualTo(_save.ActiveAttempt.Id));
                var busy = _save.BeginOfflineAsync(courseId);
                Assert.That(busy.IsCompleted, Is.True, "A busy offline action must reject without waiting for the gate.");
                Assert.That(busy.GetAwaiter().GetResult().Status, Is.EqualTo(CommandStatus.Rejected));
            };

            var result = await _save.BeginOfflineAsync(courseId);

            Assert.That(result.Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(notifications, Is.EqualTo(1));
            Assert.That(_save.IsSyncing, Is.False);
            Assert.That(_save.ActiveAttempt.Id, Is.EqualTo(result.Id));
            Assert.That(_save.Load(SaveKeys.Coins), Is.Zero);
        }

        [Test]
        public async Task FailedOfflineWriteDoesNotAcknowledgeOrPublishTheCandidate()
        {
            var data = Data();
            data.LocalPermitId = Guid.NewGuid().ToString("N");
            data.LocalAttempt = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = data.Session.Definition.CourseCatalogs[0].Courses[0].Id,
                RulesVersion = data.Session.Definition.Version
            };
            data.Write(_path);
            _save = await CreateSaveAsync();
            string durable = File.ReadAllText(_path);
            Directory.CreateDirectory(_path + ".tmp");
            int notifications = 0;
            _save.ProgressChanged += () => notifications++;

            var error = await FailureAsync<Exception>(_save.AbandonOfflineAsync());

            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(_save.ActiveAttempt.Id, Is.EqualTo(data.LocalAttempt.Id));
            Assert.That(File.ReadAllText(_path), Is.EqualTo(durable));
            Assert.That(notifications, Is.Zero);
            Assert.That(_save.IsSyncing, Is.False);
        }

        [Test]
        public async Task WaitingSubmissionOwnsItsCommandBeforeTheCallerCanChangeIt()
        {
            var data = Data();
            data.Attempt = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = data.Session.Definition.CourseCatalogs[0].Courses[0].Id,
                RulesVersion = data.Session.Definition.Version
            };
            data.Write(_path);
            _save = await CreateSaveAsync();
            var command = new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Win,
                CourseId = data.Attempt.CourseId, AttemptId = data.Attempt.Id,
                RulesVersion = data.Attempt.RulesVersion, RemainingMoves = 2
            };
            string originalId = command.Id;
            var gate = (SemaphoreSlim)typeof(UnitySaveService)
                .GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_save);
            await gate.WaitAsync();
            Task<CommandResult> operation;
            try
            {
                operation = _save.SubmitAsync(command);
                Assert.That(operation.IsCompleted, Is.False);
                command.Id = Guid.NewGuid().ToString("N");
                command.AttemptId = Guid.NewGuid().ToString("N");
                command.RemainingMoves = 999;
            }
            finally { gate.Release(); }

            var result = await operation;

            Assert.That(result.Status, Is.EqualTo(CommandStatus.Pending));
            Assert.That(result.Id, Is.EqualTo(originalId));
            var durable = PlayerSave.Read(_path, Environment, Player);
            Assert.That(durable.Pending[0].Id, Is.EqualTo(originalId));
            Assert.That(durable.Pending[0].AttemptId, Is.EqualTo(data.Attempt.Id));
            Assert.That(durable.Pending[0].RemainingMoves, Is.EqualTo(2));
        }

        private async Task<(Task Operation, QueuedContext Context, int WorkerThread)> PauseBeforeAdoptionAsync(
            Action<PlayerSave> update)
        {
            var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var release = new ManualResetEventSlim();
            var context = new QueuedContext();
            var previous = SynchronizationContext.Current;
            Task operation;
            try
            {
                SynchronizationContext.SetSynchronizationContext(context);
                operation = CommitAsync(next =>
                {
                    started.TrySetResult(Thread.CurrentThread.ManagedThreadId);
                    if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("The test did not release its worker.");
                    update(next);
                });
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
            try
            {
                Assert.That(await Task.WhenAny(started.Task, Task.Delay(5000)), Is.SameAs(started.Task));
                release.Set();
                Assert.That(await Task.WhenAny(context.Posted, Task.Delay(5000)), Is.SameAs(context.Posted));
                return (operation, context, await started.Task);
            }
            finally { release.Set(); }
        }

        private sealed class QueuedContext : SynchronizationContext
        {
            private readonly ConcurrentQueue<(SendOrPostCallback Callback, object State)> _callbacks = new();
            private readonly TaskCompletionSource<bool> _posted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public Task Posted => _posted.Task;

            public override void Post(SendOrPostCallback callback, object state)
            {
                _callbacks.Enqueue((callback, state));
                _posted.TrySetResult(true);
            }

            public void Run()
            {
                var previous = Current;
                try
                {
                    SetSynchronizationContext(this);
                    while (_callbacks.TryDequeue(out var callback)) callback.Callback(callback.State);
                }
                finally { SetSynchronizationContext(previous); }
            }
        }

        private static PlayerSave Data()
        {
            var data = PlayerSave.New(Environment, Player);
            string profile = "test-project/" + Environment + "/" + Player;
            data.Session = new SessionInfo
            {
                Definition = EconomyConfigTests.LoadDefinition(), ProfileKey = profile,
                AccountId = RequestFingerprint.AccountId(profile)
            };
            return data;
        }

        private Task<UnitySaveService> CreateSaveAsync() => UnitySaveService.CreateAsync(_directory, Environment, Player,
            _ => Task.FromException<string>(new InvalidOperationException("This local test does not request integrity.")));

        private Task CommitAsync(Action<PlayerSave> update, Dictionary<string, int> snapshotValues = null,
            AttemptData snapshotAttempt = null, OfflinePermit snapshotOffline = null) =>
            (Task)typeof(UnitySaveService).GetMethod("CommitAsync", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_save, new object[] { update, null, snapshotValues, snapshotAttempt, snapshotOffline });

        private static async Task<T> FailureAsync<T>(Task operation) where T : Exception
        {
            try { await operation; }
            catch (T error) { return error; }
            Assert.Fail("Expected " + typeof(T).Name + ".");
            return null;
        }
    }
}
