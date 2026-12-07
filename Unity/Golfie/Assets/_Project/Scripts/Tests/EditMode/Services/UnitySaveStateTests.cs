using System;
using System.IO;
using System.Reflection;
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
        public void RestartDoesNotTreatCachedServerTimeAsCurrent(int cachedDays)
        {
            var data = Data();
            data.Session.ServerUnixTime = DateTimeOffset.UtcNow.AddDays(cachedDays).ToUnixTimeSeconds();
            data.Write(_path);
            _save = CreateSave();

            long before = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long estimate = _save.EstimatedServerUnixTime;
            long after = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            Assert.That(estimate, Is.InRange(before, after));
            Assert.That(estimate, Is.Not.EqualTo(_save.Session.ServerUnixTime));
        }

        [Test]
        public void OfflineAbandonReportsRejectionUntilItCanCommit()
        {
            var data = Data();
            data.LocalPermitId = Guid.NewGuid().ToString("N");
            data.LocalAttempt = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = data.Session.Definition.CourseCatalogs[0].Courses[0].Id,
                RulesVersion = data.Session.Definition.Version
            };
            data.Write(_path);
            _save = CreateSave();
            _save.SetSuspended(true);

            Assert.That(_save.AbandonOffline().Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(PlayerSave.Read(_path, Environment, Player).LocalAttempt.Id, Is.EqualTo(data.LocalAttempt.Id));

            _save.SetSuspended(false);
            Assert.That(_save.AbandonOffline().Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(_save.ActiveAttempt, Is.Null);
            Assert.That(PlayerSave.Read(_path, Environment, Player).LocalAttempt, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InvalidSessionAdoptionCannotReplaceLiveOrDurableUncertainState(bool retained)
        {
            var data = PlayerSaveTests.State();
            data.PlayerId = Player;
            data.Environment = Environment;
            data.Session.ProfileKey = "test-project/" + Environment + "/" + Player;
            data.Session.AccountId = RequestFingerprint.AccountId(data.Session.ProfileKey);
            data.Write(_path);
            string durable = File.ReadAllText(_path);
            _save = CreateSave();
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
            invalid.Progression.InitialRequirement = 0;
            candidate.Values[SaveKeys.Coins.Name] = 999;

            // Exercise the real durable-before-publish boundary without a network or a substitute service.
            var commit = typeof(UnitySaveService).GetMethod("Commit", BindingFlags.Instance | BindingFlags.NonPublic);
            var error = Assert.Throws<TargetInvocationException>(() => commit.Invoke(_save, new object[] { candidate, null }));

            Assert.That(error.InnerException, Is.InstanceOf<InvalidDataException>());
            Assert.That(error.InnerException.InnerException, Is.InstanceOf<ArgumentException>());
            Assert.That(_save.Session, Is.SameAs(previousSession));
            Assert.That(_save.Load(SaveKeys.Coins), Is.EqualTo(100));
            Assert.That(_save.PendingCount, Is.EqualTo(1));
            Assert.That(File.ReadAllText(_path), Is.EqualTo(durable));
            Assert.That(PlayerSave.Read(_path, Environment, Player).InFlight.BatchId, Is.EqualTo(data.InFlight.BatchId));
        }

        [Test]
        public void ReplacedServerPermitKeepsLocalCourseAndClaimBoundToOriginalVersion()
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
            _save = CreateSave();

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
            typeof(UnitySaveService).GetMethod("Commit", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_save, new object[] { candidate, null });

            var config = UnityEngine.ScriptableObject.CreateInstance<Golfie.Economy.EconomyConfig>();
            try
            {
                config.SetDefinitions(_save.Session.Definition, _save.Session.RetainedDefinitions);
                Assert.That(config.FindCourse(courseId, originalVersion).MoveLimit, Is.EqualTo(originalMoves));
                Assert.That(config.FindCourse(courseId).MoveLimit, Is.EqualTo(originalMoves + 5));
            }
            finally { UnityEngine.Object.DestroyImmediate(config); }

            var result = _save.CompleteOffline(new GameCommand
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
        public void UnresolvedOnlineBeginCannotStartAnOfflineRound(bool inFlight)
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
            _save = CreateSave();

            var result = _save.BeginOffline(courseId);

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
        public void PendingResultsStillAllowTheNextOfflineRound(CommandKind kind, int expectedSlot)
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
            _save = CreateSave();

            var result = _save.BeginOffline(courseId);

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

        private UnitySaveService CreateSave() => new(_directory, Environment, Player,
            _ => Task.FromException<string>(new InvalidOperationException("This local test does not request integrity.")));
    }
}
