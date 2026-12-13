using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Golfie.Contracts;
using NUnit.Framework;

namespace Golfie.Save.Tests
{
    [Category("Integration")]
    public sealed class UnitySaveStateTests
    {
        private const string Project = "test-project";
        private const string Environment = "test-environment";
        private const string Included = "golfie_advertising_v1,golfie_club_v1,golfie_continue_v1," +
            "golfie_courses_core_v1,golfie_daily_gifts_v1,golfie_progression_v1,golfie_shop_core_v1,golfie_wins_v1";
        private const string Wins = "golfie_wins_v2";
        private static readonly string Updated = Included.Replace("golfie_wins_v1", Wins);
        private string _directory;
        private EconomyDefinition _bundle;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "Golfie-Save-" + Guid.NewGuid().ToString("N"));
            _bundle = new EconomyDefinition
            {
                Version = Included,
                CourseCatalogs = new[] { new CourseCatalogDefinition
                {
                    Id = "core", Courses = new[] { new CourseDefinition { Id = "first", Approved = true } }
                } },
                ShopCatalogs = new[] { new ShopCatalogDefinition { Id = "core" } }
            };
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public async Task DisposalDuringContentPreparationCannotPublishIntoAnotherAccount()
        {
            var install = Storage();
            Activate(install, Open(install, Included));
            using var save = UnitySaveService.CreatePractice();
            int notifications = 0;
            save.SessionChanged += () => notifications++;
            save.StatusChanged += () => notifications++;
            try
            {
                await save.AttachPlayerAsync(_directory, Environment, "first", _ => throw new InvalidOperationException(),
                    Project, _bundle, _ =>
                    {
                        save.Dispose();
                        return Task.CompletedTask;
                    });
                Assert.Fail("A disposed account cannot adopt this installation.");
            }
            catch (ObjectDisposedException)
            {
                Assert.That(save.Session, Is.Null);
                Assert.That(notifications, Is.Zero);
                Assert.That(Storage().Restore().Values[SaveKeys.Coins.Name], Is.EqualTo(80));
            }
        }

        [Test]
        public async Task UpdatedDomainsSurviveRestartWithoutRewritingUnchangedContent()
        {
            var install = Storage();
            var session = Open(install, Updated);
            session.Resources = new Dictionary<string, string> { [Wins] = "{\"XpCompletion\":77}" };
            var saved = Activate(install, session);
            Assert.That(session.Definition.CourseCatalogs, Is.SameAs(_bundle.CourseCatalogs));
            Assert.That(session.Definition.ShopCatalogs, Is.SameAs(_bundle.ShopCatalogs));
            string path = Directory.GetFiles(_directory, "golfie_*.json", SearchOption.AllDirectories)[0];
            var modified = File.GetLastWriteTimeUtc(path);
            var unchanged = Open(install, Updated);
            Assert.That(install.Resolve(unchanged, saved), Is.Null);
            Assert.That(unchanged.Definition, Is.SameAs(session.Definition));

            using var offline = await RestoreAsync();
            Assert.That(offline.IsOnline, Is.False);
            Assert.That(offline.Session.Definition.Wins.XpCompletion, Is.EqualTo(77));
            Assert.That(offline.Load(SaveKeys.Coins), Is.EqualTo(80));
            Assert.That(Directory.GetFiles(_directory, "golfie_*.json", SearchOption.AllDirectories), Has.Length.EqualTo(1));
            Assert.That(File.GetLastWriteTimeUtc(path), Is.EqualTo(modified));
            string checkpoint = Directory.GetFiles(_directory, "player_*.json", SearchOption.AllDirectories)[0];
            Assert.That(File.ReadAllText(checkpoint), Does.Not.Contain("XpCompletion"));
        }

        [Test]
        public void AccountsShareResourcesButKeepIndependentAssignmentsAcrossRollbackAndBuildUpdates()
        {
            var player = Storage();
            var session = Open(player, Updated);
            session.Resources = new Dictionary<string, string> { [Wins] = "{\"XpCompletion\":77}" };
            Activate(player, session);

            var second = Storage("second");
            Assert.That(second.Restore().Session, Is.Null);
            Assert.That(second.InstalledKeys, Does.Contain(Wins));
            Activate(second, Open(second, Updated));
            Activate(player, Open(player, Included));
            Assert.That(Storage().Restore().Session.Definition, Is.SameAs(_bundle));
            Assert.That(Storage("second").Restore().Session.Definition.Wins.XpCompletion, Is.EqualTo(77));
            Assert.That(Storage(environment: "other").InstalledKeys, Does.Not.Contain(Wins));
            Assert.That(Storage(project: "other").Restore().Session, Is.Null);

            _bundle = session.Definition;
            Assert.That(Storage("second").Restore().Session.Definition, Is.SameAs(_bundle));
            Assert.That(Directory.GetFiles(_directory, "golfie_*.json", SearchOption.AllDirectories), Is.Empty);
        }

        [Test]
        public void PartialDownloadAndInterruptedCommitLeaveThePriorSelectionIntact()
        {
            var install = Storage();
            var original = Activate(install, Open(install, Included));
            var replacement = Open(install, Updated);
            Assert.Throws<InvalidDataException>(() => install.Resolve(replacement, original));

            replacement.Resources = new Dictionary<string, string> { [Wins] = "{\"XpCompletion\":77}" };
            var staged = install.Resolve(replacement, original);
            var next = original.Candidate();
            next.AcceptSession(replacement);
            string path = Directory.GetFiles(_directory, "player_*.json", SearchOption.AllDirectories)[0];
            Directory.CreateDirectory(path + ".tmp");
            var error = Assert.Catch<Exception>(() => install.Commit(next, staged));
            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(Storage().Restore().Session.Selection, Is.EqualTo(Included));
        }

        [Test]
        public async Task OfflineSlotAndUncertainBatchSurviveRestartWithoutBankingPendingRewards()
        {
            var install = Storage();
            Activate(install, Open(install, Included));
            using (var offline = await RestoreAsync())
            {
                var started = await offline.BeginOfflineAsync("first");
                Assert.That(started.Status, Is.EqualTo(CommandStatus.Applied));
            }
            using (var resumed = await RestoreAsync())
            {
                Assert.That(resumed.ActiveAttempt.RulesVersion, Is.EqualTo(Included));
                var submitted = await resumed.CompleteOfflineAsync(new GameCommand
                {
                    Id = Guid.NewGuid().ToString("N"), AttemptId = resumed.ActiveAttempt.Id, CourseId = "first"
                });
                Assert.That(submitted.Status, Is.EqualTo(CommandStatus.Pending));
                Assert.That(resumed.Load(SaveKeys.Coins), Is.EqualTo(80));
                Assert.That(resumed.CanBeginOffline("first"), Is.False);
            }

            var queued = install.Restore();
            var request = queued.PrepareBatch();
            install.Commit(queued);
            var recovered = Storage().Restore();
            Assert.That(recovered.Pending[0].OfflineSlot, Is.Zero);
            Assert.That(recovered.Request().BatchId, Is.EqualTo(request.BatchId));
            Assert.That(RequestFingerprint.Batch(install.Profile, recovered.Request()), Is.EqualTo(queued.InFlight.Fingerprint));
        }

        [TestCase("wins", false)]
        [TestCase("courses_core", false)]
        [TestCase("shop_core", true)]
        public async Task OnlyRelevantDeadlinesCloseRewardedOfflinePlay(string domain, bool eligible)
        {
            var install = Storage();
            var session = Open(install, Included);
            session.Offline.Deadlines = new Dictionary<string, long> { [domain] = 1 };
            Activate(install, session);
            using var offline = await RestoreAsync();
            Assert.That(offline.CanBeginOffline("first"), Is.EqualTo(eligible));
            Assert.That(offline.IsOnline, Is.False);
        }

        private EconomyInstallation Storage(string player = "first", string environment = Environment, string project = Project) =>
            new(_directory, project, environment, player, _bundle);

        private Task<UnitySaveService> RestoreAsync() =>
            UnitySaveService.CreateAsync(_directory, Environment, "first", _ => throw new InvalidOperationException(),
                Project, _bundle, _ => Task.CompletedTask);

        private static SessionInfo Open(EconomyInstallation installation, string version) => new()
        {
            Selection = version, RevisionAtOpen = 1, ProfileKey = installation.Profile,
            AccountId = RequestFingerprint.AccountId(installation.Profile),
            Progress = new Dictionary<string, int> { [SaveKeys.Coins.Name] = 80 },
            Offline = new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), EligibleCourses = new[] { "first" },
                Capacity = 1, RulesVersion = new EconomyDefinition { Version = version }.RewardVersion,
                ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600
            }
        };

        private static PlayerSave Activate(EconomyInstallation installation, SessionInfo session)
        {
            var next = installation.Restore();
            var staged = installation.Resolve(session, next);
            next.AcceptSession(session);
            installation.Commit(next, staged, prune: true);
            return next;
        }
    }
}
