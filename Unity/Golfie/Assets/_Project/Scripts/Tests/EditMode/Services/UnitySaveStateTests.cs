using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Services;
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
        private const string WinsJson = "{\"XpCompletion\":77}";
        private static readonly string Updated = Included.Replace("golfie_wins_v1", Wins);
        private string _directory;
        private EconomyDefinition _bundle;
        private IContentService _content;

        [SetUp]
        public void SetUp()
        {
            // Leave room for the two SHA-256 names and recovery suffix under Windows MAX_PATH.
            _directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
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
            _content?.Dispose();
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        private sealed class DisposingInstaller : IContentInstaller
        {
            internal IDisposable Save;

            public Task PrepareAsync(EconomyDefinition definition, IReadOnlyDictionary<string, int> progress,
                bool allowDownload)
            {
                Assert.That(allowDownload, Is.False);
                Save.Dispose();
                return Task.CompletedTask;
            }
        }

        [Test]
        public async Task DisposalDuringContentPreparationCannotPublishIntoAnotherAccount()
        {
            var install = Storage();
            Activate(install, Open(install, Included));
            var installer = new DisposingInstaller();
            using var save = new UnitySaveService(_directory, Environment, Project, _bundle, new PlayIntegrity(0), installer);
            installer.Save = save;
            int notifications = 0;
            save.SessionChanged += () => notifications++;
            save.StatusChanged += () => notifications++;
            try
            {
                await save.AttachPlayerAsync("first");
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
            var session = UpdatedWins(install);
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
            Assert.That(File.ReadAllText(Checkpoint()), Does.Not.Contain("XpCompletion"));
        }

        [Test]
        public void AccountsShareResourcesButKeepIndependentAssignmentsAcrossRollbackAndBuildUpdates()
        {
            var player = Storage();
            var session = UpdatedWins(player);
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
        public async Task CheckoutRetainsOnlyItsShopDomainsAcrossRollbackAccountSwitchAndAppUpgrade()
        {
            const string core = "golfie_shop_core_v1";
            const string eventShop = "golfie_shop_winter_v3";
            var install = Storage();
            var sale = UpdatedWins(install);
            sale.Selection = Updated.Replace(core, core + "," + eventShop);
            sale.Resources[eventShop] = "{\"Id\":\"winter\"}";
            var saved = Activate(install, sale);
            var request = new PreparePurchaseRequest
            {
                RequestId = Guid.NewGuid().ToString("N"), ExpectedRulesVersion = core + "," + eventShop
            };
            var next = saved.Candidate();
            install.RetainCheckout(next, request, 100);
            Assert.That(saved.Checkouts, Is.Null);
            install.Commit(next);
            Activate(install, Open(install, Included), next);
            var other = Storage("second");
            Activate(other, Open(other, Included));
            Assert.That(other.Restore().Checkouts, Is.Null);
            Assert.That(other.InstalledKeys, Does.Contain(eventShop).And.Not.Contain(Wins));

            _bundle = EconomyResources.Resolve(Included.Replace(core, "golfie_shop_core_v2"),
                (_, _) => new ShopCatalogDefinition { Id = "core" }, _bundle);
            install = Storage();
            var restored = install.Restore();
            Assert.That(restored.Session.Definition.Version, Is.EqualTo(Included));
            Assert.That(restored.Checkouts[request.RequestId].RulesVersion, Is.EqualTo(request.ExpectedRulesVersion));
            Assert.That(restored.AbandonedCheckouts(99, new HashSet<string>()), Is.Null);
            Assert.That(restored.AbandonedCheckouts(100, new HashSet<string> { request.RequestId }), Is.Null);
            Assert.That(restored.AbandonedCheckouts(100, new HashSet<string>()), Is.EquivalentTo(new[] { request.RequestId }));

            using var save = await RestoreAsync();
            await save.ReleaseCheckoutAsync(request.RequestId);
            Assert.That(Storage().Restore().Checkouts, Is.Null);
            Assert.That(Storage().InstalledKeys, Does.Not.Contain(eventShop).And.Contain(core));
        }

        [Test]
        public void PartialDownloadAndInterruptedCommitLeaveThePriorSelectionIntact()
        {
            var install = Storage();
            var original = Activate(install, Open(install, Included));
            var replacement = Open(install, Updated);
            Assert.Throws<InvalidDataException>(() => install.Resolve(replacement, original));

            replacement.Resources = new Dictionary<string, string> { [Wins] = WinsJson };
            var staged = install.Resolve(replacement, original);
            var next = original.Candidate();
            next.AcceptSession(replacement);
            Directory.CreateDirectory(Checkpoint() + ".tmp");
            var error = Assert.Catch<Exception>(() => install.Commit(next, staged));
            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(Storage().Restore().Session.Selection, Is.EqualTo(Included));
        }

        [Test]
        public void ATruncatedFirstCheckpointIsPreservedWithoutBlockingPracticeOrTheNextSync()
        {
            var install = Storage();
            Activate(install, Open(install, Included));
            string path = Checkpoint();
            File.Move(path, path + ".tmp");
            const string fragment = "{\"Pending\":[{\"Id\":\"unfinished";
            File.WriteAllText(path + ".tmp", fragment);

            Assert.That(Storage().Restore().Session, Is.Null);
            Activate(install, Open(install, Included));
            var evidence = Directory.GetFiles(_directory, "*.incomplete-*", SearchOption.AllDirectories);
            Assert.That(File.ReadAllText(evidence[0]), Is.EqualTo(fragment));
            Assert.That(Storage().Restore().Session.Definition, Is.SameAs(_bundle));
        }

        [Test]
        public void AnUpgradeKeepsTheInstalledSelectionAndFlagsOnlyTheUnresumableLocalRound()
        {
            var install = Storage();
            var session = UpdatedWins(install);
            session.RetainedSelections = new[] { Included };
            var saved = Activate(install, session);
            saved.LocalAttempt = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), RulesVersion = Included, CourseId = "first"
            };
            saved.LocalPermitId = saved.Offline.Id;
            install.Commit(saved);

            _bundle = EconomyResources.Resolve(Included.Replace("wins_v1", "wins_v3"), (_, _) => new WinDefinition(), _bundle);
            var restored = Storage().Restore();
            Assert.That(restored.Session.Definition.Version, Is.EqualTo(Updated));
            Assert.That(restored.Session.Definition.Wins.XpCompletion, Is.EqualTo(77));
            Assert.That(restored.LocalAttempt.Id, Is.EqualTo(saved.LocalAttempt.Id));
            Assert.That(restored.UnavailableOfflineRound, Is.True);
        }

        [Test]
        public void RollbackReinstallsFilesPrunedAfterTheirLastRoundEnded()
        {
            var install = Storage();
            var playing = Activate(install, UpdatedWins(install));
            playing.LocalAttempt = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), RulesVersion = Updated, CourseId = "first"
            };
            playing.LocalPermitId = playing.Offline.Id;
            var next = Activate(install, Open(install, Included), playing);
            Assert.That(next.Session.RetainedDefinitions[0], Is.SameAs(playing.Session.Definition));
            next.EndOfflineRound();
            install.Commit(next, prune: true);
            Assert.That(install.InstalledKeys, Does.Not.Contain(Wins));

            Activate(install, UpdatedWins(install), next);
            Assert.That(Storage().Restore().Session.Definition.Version, Is.EqualTo(Updated));
        }

        [Test]
        public void OneDeltaRepairsDamagedFilesWithoutDownloadingHealthySiblings()
        {
            const string shop = "golfie_shop_core_v2";
            const string club = "golfie_club_v2";
            string version = Updated.Replace("golfie_shop_core_v1", shop).Replace("golfie_club_v1", club);
            var install = Storage();
            var session = Open(install, version);
            var delta = new Dictionary<string, string>
            {
                [shop] = "{\"Id\":\"core\"}", [club] = "{}", [Wins] = WinsJson
            };
            session.Resources = delta;
            Activate(install, session);
            File.WriteAllText(DomainFile(shop), "{\"Id\":\"wrong\"}");
            File.WriteAllText(DomainFile(Wins), "{");

            var restart = Storage();
            var prior = restart.Restore();
            Assert.That(prior.Session.Definition, Is.Null);
            Assert.That(restart.InstalledKeys, Does.Contain(club).And.Not.Contain(shop).And.Not.Contain(Wins));
            var repaired = Open(restart, version);
            delta.Remove(club);
            repaired.Resources = delta;
            var staged = restart.Resolve(repaired, prior);
            prior.AcceptSession(repaired);
            restart.Commit(prior, staged);
            Assert.That(Storage().Restore().Session.Definition.Version, Is.EqualTo(version));

            string DomainFile(string key) => Directory.GetFiles(_directory, key + ".json", SearchOption.AllDirectories)[0];
        }

        [Test]
        public async Task OfflineSlotAndUncertainBatchSurviveRestartWithoutBankingPendingRewards()
        {
            var install = Storage();
            Activate(install, UpdatedWins(install));
            using (var offline = await RestoreAsync())
            {
                var started = await offline.BeginOfflineAsync("first");
                Assert.That(started.Status, Is.EqualTo(CommandStatus.Applied));
            }
            using (var resumed = await RestoreAsync())
            {
                Assert.That(resumed.ActiveAttempt.RulesVersion, Is.EqualTo(Updated));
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
            string path = Checkpoint();
            File.Move(path, path + ".tmp");
            var second = Storage("second");
            Activate(second, Open(second, Included));
            var recovered = Storage().Restore();
            Assert.That(File.Exists(path), Is.True);
            Assert.That(recovered.Session.Definition.Version, Is.EqualTo(Updated));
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

        private string Checkpoint() => Directory.GetFiles(_directory, "player_*.json", SearchOption.AllDirectories)[0];

        private static SessionInfo UpdatedWins(EconomyInstallation installation)
        {
            var session = Open(installation, Updated);
            session.Resources = new Dictionary<string, string> { [Wins] = WinsJson };
            return session;
        }

        private EconomyInstallation Storage(string player = "first", string environment = Environment, string project = Project) =>
            new(_directory, project, environment, player, _bundle);

        private async Task<UnitySaveService> RestoreAsync()
        {
            _content?.Dispose();
            _content = new AddressableContent<Golfie.UI.CourseMap>(_bundle, _bundle.CourseCatalogs[0].Id);
            var save = new UnitySaveService(_directory, Environment, Project, _bundle, new PlayIntegrity(0), _content);
            await save.AttachPlayerAsync("first");
            return save;
        }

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

        private static PlayerSave Activate(EconomyInstallation installation, SessionInfo session, PlayerSave previous = null)
        {
            var next = previous?.Candidate() ?? installation.Restore();
            var staged = installation.Resolve(session, next);
            next.AcceptSession(session);
            installation.Commit(next, staged, prune: true);
            return next;
        }
    }
}
