using System;
using System.Collections.Generic;
using System.IO;
using Golfie.Contracts;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Golfie.Save.Tests
{
    [Category("Integration")]
    public sealed class PlayerSaveTests
    {
        private string _directory, _path;

        [SetUp]
        public void CreateDirectory()
        {
            _directory = Path.Combine(Path.GetTempPath(), "GolfiePlayerSaveTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _path = Path.Combine(_directory, "player.json");
        }

        [TearDown]
        public void RemoveDirectory()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void InterruptedRequestRetainsTheExactBatchAndConfirmedBalanceAcrossRestart()
        {
            var saved = State();
            string fingerprint = RequestFingerprint.Batch(saved.Session.ProfileKey, saved.InFlight);
            saved.Write(_path);
            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);
            Assert.That(restored.Values[SaveKeys.Coins.Name], Is.EqualTo(100));
            Assert.That(restored.Pending.Count, Is.EqualTo(1));
            Assert.That(restored.InFlight.BatchId, Is.EqualTo(saved.InFlight.BatchId));
            Assert.That(restored.InFlight.ExpectedRevision, Is.EqualTo(10));
            Assert.That(RequestFingerprint.Batch(restored.Session.ProfileKey, restored.InFlight), Is.EqualTo(fingerprint));
            Assert.That(restored.Session.Definition.CourseCatalogs[0].Id, Is.EqualTo("main"));
            Assert.That(restored.Session.Definition.CourseCatalogs[0].Courses[0].Id, Is.EqualTo("main_01"));
            Assert.That(restored.Session.Definition.CourseCatalogs[0].Courses[0].MoveLimit, Is.EqualTo(5));
            Assert.That(restored.Session.Definition.Manifest.CourseCatalogs, Is.EqualTo(saved.Session.Definition.Manifest.CourseCatalogs));
            Assert.That(restored.Session.Definition.DailyGifts, Is.EqualTo(saved.Session.Definition.DailyGifts));
            Assert.That(restored.Session.Definition.Progression.Ranks, Is.EqualTo(saved.Session.Definition.Progression.Ranks));
            Assert.That(restored.Session.Definition.Club.Tiers, Is.EqualTo(saved.Session.Definition.Club.Tiers));
            Assert.That(restored.Session.Definition.Catalogs[0].Items[0].Grants, Is.EqualTo(saved.Session.Definition.Catalogs[0].Items[0].Grants));
        }

        [Test]
        public void NewCommandAndExactBatchSurviveOneDurableWriteBeforeSending()
        {
            var saved = State();
            var command = saved.Pending[0];
            saved.Pending.Clear();
            saved.InFlight = null;
            saved.Write(_path);
            var candidate = saved.Clone();
            candidate.Pending.Add(PlayerSave.Copy(command));
            Assert.That(candidate.PrepareBatch(), Is.True);
            string fingerprint = RequestFingerprint.Batch(candidate.Session.ProfileKey, candidate.InFlight);

            candidate.Write(_path);

            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);
            var backup = PlayerSave.Read(_path + ".bak", saved.Environment, saved.PlayerId);
            Assert.That(backup.Pending, Is.Empty, "There must be no intermediate queue-only write.");
            Assert.That(backup.InFlight, Is.Null);
            Assert.That(restored.Pending[0].Id, Is.EqualTo(command.Id));
            Assert.That(restored.InFlight.Commands[0].Id, Is.EqualTo(command.Id));
            Assert.That(restored.InFlight.ExpectedRevision, Is.EqualTo(saved.Revision));
            Assert.That(restored.InFlight.Commands[0], Is.Not.SameAs(restored.Pending[0]));
            string batchId = restored.InFlight.BatchId;
            Assert.That(restored.PrepareBatch(), Is.False, "A restarted batch remains uncertain and must keep its original ID.");
            Assert.That(restored.InFlight.BatchId, Is.EqualTo(batchId));
            Assert.That(RequestFingerprint.Batch(restored.Session.ProfileKey, restored.InFlight), Is.EqualTo(fingerprint));
            Assert.That(saved.Pending, Is.Empty);
            Assert.That(saved.InFlight, Is.Null);
        }

        [Test]
        public void FailedCombinedWriteCannotPublishEitherTheCommandOrItsBatch()
        {
            var saved = State();
            var command = saved.Pending[0];
            saved.Pending.Clear();
            saved.InFlight = null;
            saved.Write(_path);
            string durable = File.ReadAllText(_path);
            var candidate = saved.Clone();
            candidate.Pending.Add(PlayerSave.Copy(command));
            candidate.PrepareBatch();
            Directory.CreateDirectory(_path + ".tmp");

            var error = Assert.Catch<Exception>(() => candidate.Write(_path));

            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(saved.Pending, Is.Empty);
            Assert.That(saved.InFlight, Is.Null);
            Assert.That(File.ReadAllText(_path), Is.EqualTo(durable));
            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);
            Assert.That(restored.Pending, Is.Empty);
            Assert.That(restored.InFlight, Is.Null);
        }

        [TestCase(CommandKind.Win, false, false)]
        [TestCase(CommandKind.OfflineWin, true, false)]
        [TestCase(CommandKind.OfflineWin, false, true)]
        public void OfflineBatchStopsAtAnotherCommandKindPermitOrRulesVersion(CommandKind kind, bool anotherPermit, bool anotherVersion)
        {
            var saved = State();
            saved.InFlight = null;
            saved.Pending[0].Kind = CommandKind.OfflineWin;
            var next = PlayerSave.Copy(saved.Pending[0]);
            next.Id = Guid.NewGuid().ToString("N");
            next.Kind = kind;
            if (anotherPermit) next.AttemptId = Guid.NewGuid().ToString("N");
            if (anotherVersion) next.RulesVersion++;
            saved.Pending.Add(next);

            saved.PrepareBatch();

            Assert.That(saved.InFlight.Commands, Has.Length.EqualTo(1));
            Assert.That(saved.InFlight.Commands[0].Id, Is.EqualTo(saved.Pending[0].Id));
            Assert.That(saved.Pending, Has.Count.EqualTo(2));
        }

        [Test]
        public void OfflineBatchKeepsTheRemainingClaimsQueuedBeyondTheBatchLimit()
        {
            var saved = State();
            saved.InFlight = null;
            saved.Pending[0].Kind = CommandKind.OfflineWin;
            for (int slot = 1; slot <= EconomyLimits.BatchCommands; slot++)
            {
                var command = PlayerSave.Copy(saved.Pending[0]);
                command.Id = Guid.NewGuid().ToString("N");
                command.OfflineSlot = slot;
                saved.Pending.Add(command);
            }

            saved.PrepareBatch();
            saved.Validate();

            Assert.That(saved.InFlight.Commands, Has.Length.EqualTo(EconomyLimits.BatchCommands));
            Assert.That(saved.Pending, Has.Count.EqualTo(EconomyLimits.BatchCommands + 1));
            Assert.That(saved.InFlight.Commands[EconomyLimits.BatchCommands - 1].OfflineSlot,
                Is.EqualTo(EconomyLimits.BatchCommands - 1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RefreshedCandidateOwnsItsServerSnapshotAndKeepsLocalUncertainWork(bool cleared)
        {
            var saved = State();
            saved.Offline = new OfflinePermit { Id = Guid.NewGuid().ToString("N"), RulesVersion = 1, Capacity = 6 };
            saved.LocalAttempt = PlayerSave.Copy(saved.Attempt);
            saved.LocalPermitId = saved.Offline.Id;
            saved.LocalSlot = 2;
            var values = new Dictionary<string, int> { [SaveKeys.Coins.Name] = 25 };
            var attempt = cleared ? null : PlayerSave.Copy(saved.Attempt);
            var offline = cleared ? null : new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), RulesVersion = 1, Capacity = 6
            };
            var candidate = saved.Clone(values, attempt, offline);
            candidate.Revision++;

            candidate.Write(_path);

            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);
            Assert.That(restored.Values[SaveKeys.Coins.Name], Is.EqualTo(25));
            Assert.That(restored.Attempt?.Id, Is.EqualTo(attempt?.Id));
            Assert.That(restored.Offline?.Id, Is.EqualTo(offline?.Id));
            Assert.That(restored.LocalPermitId, Is.EqualTo(saved.LocalPermitId));
            Assert.That(restored.LocalSlot, Is.EqualTo(2));
            Assert.That(restored.LocalAttempt.Id, Is.EqualTo(saved.LocalAttempt.Id));
            Assert.That(restored.InFlight.BatchId, Is.EqualTo(saved.InFlight.BatchId));
            Assert.That(restored.Pending[0].Id, Is.EqualTo(saved.Pending[0].Id));
            candidate.Values[SaveKeys.Coins.Name] = 5;
            candidate.Pending[0].CoinPickups = 8;
            candidate.InFlight.Commands[0].CoinPickups = 8;
            candidate.LocalAttempt.AbilityUses["undo"] = 1;
            if (!cleared)
            {
                candidate.Attempt.Continues++;
                candidate.Offline.NextSlot++;
            }
            Assert.That(saved.Values[SaveKeys.Coins.Name], Is.EqualTo(100));
            Assert.That(saved.Pending[0].CoinPickups, Is.EqualTo(1));
            Assert.That(saved.InFlight.Commands[0].CoinPickups, Is.EqualTo(1));
            Assert.That(saved.LocalAttempt.AbilityUses, Is.Empty);
            Assert.That(saved.Attempt.Continues, Is.Zero);
            Assert.That(saved.Offline.NextSlot, Is.Zero);
        }

        [TestCase("development", "other-player")]
        [TestCase("production", "player-a")]
        public void AFileCannotMoveProgressIntoAnotherPlayerOrEnvironment(string environment, string playerId)
        {
            State().Write(_path);
            string original = File.ReadAllText(_path);
            Assert.Throws<InvalidDataException>(() => PlayerSave.Read(_path, environment, playerId));
            Assert.That(File.ReadAllText(_path), Is.EqualTo(original));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BackupRecoveryPreservesUncertainCommandsWithoutRewritingTheDamagedPrimary(bool missing)
        {
            var saved = State();
            saved.Write(_path);
            var next = saved.Clone();
            next.Revision = 11;
            next.Values[SaveKeys.Coins.Name] = 120;
            next.Write(_path);
            if (missing) File.Delete(_path);
            else File.WriteAllText(_path, "{broken");

            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);
            Assert.That(restored.Revision, Is.EqualTo(10));
            Assert.That(restored.Pending[0].Id, Is.EqualTo(saved.Pending[0].Id));
            Assert.That(restored.InFlight.BatchId, Is.EqualTo(saved.InFlight.BatchId));
            if (missing) Assert.That(File.Exists(_path), Is.False);
            else Assert.That(File.ReadAllText(_path), Is.EqualTo("{broken"));
        }

        [Test]
        public void AFailedCandidateWriteKeepsLiveStateAndTheLastDurableBatch()
        {
            var saved = State();
            saved.Write(_path);
            var candidate = saved.Clone();
            candidate.Acknowledge(saved.InFlight, Applied(saved));
            string blocked = Path.Combine(_directory, "file-is-not-a-directory");
            File.WriteAllText(blocked, "occupied");
            Assert.Throws<IOException>(() => candidate.Write(Path.Combine(blocked, "player.json")));
            Assert.That(saved.Revision, Is.EqualTo(10));
            Assert.That(saved.Values[SaveKeys.Coins.Name], Is.EqualTo(100));
            Assert.That(saved.Pending.Count, Is.EqualTo(1));
            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);
            Assert.That(restored.InFlight.BatchId, Is.EqualTo(saved.InFlight.BatchId));
        }

        [Test]
        public void LocalRoundKeepsItsOriginalPermitAndSlotAcrossRefreshAndRestart()
        {
            var saved = State();
            saved.LocalAttempt = PlayerSave.Copy(saved.Attempt);
            saved.LocalPermitId = Guid.NewGuid().ToString("N");
            saved.LocalSlot = 2;
            var refreshed = saved.Clone();
            refreshed.Offline = new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), RulesVersion = 2, Capacity = 6, NextSlot = 0
            };
            refreshed.Write(_path);
            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);
            Assert.That(restored.LocalPermitId, Is.EqualTo(saved.LocalPermitId));
            Assert.That(restored.LocalPermitId, Is.Not.EqualTo(restored.Offline.Id));
            Assert.That(restored.LocalSlot, Is.EqualTo(2));
            Assert.That(restored.LocalAttempt.RulesVersion, Is.EqualTo(1));
        }

        [Test]
        public void InvalidPrimaryStateRecoversTheLastValidUncertainBatch()
        {
            var saved = State();
            saved.Write(_path);
            saved.Clone().Write(_path);
            var invalid = saved.Clone();
            invalid.Pending[0] = null;
            string damaged = JsonConvert.SerializeObject(invalid);
            File.WriteAllText(_path, damaged);
            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);
            Assert.That(restored.Pending[0].Id, Is.EqualTo(saved.Pending[0].Id));
            Assert.That(restored.InFlight.BatchId, Is.EqualTo(saved.InFlight.BatchId));
            Assert.That(File.ReadAllText(_path), Is.EqualTo(damaged));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IncompleteTuningRecoversTheLastValidDefinition(bool brokenClub)
        {
            var saved = State();
            saved.Write(_path);
            saved.Clone().Write(_path);
            var invalid = saved.Clone();
            invalid.Session = PlayerSave.Copy(saved.Session);
            if (brokenClub) invalid.Session.Definition.Club.Tiers = null;
            else invalid.Session.Definition.Progression.Ranks = null;
            File.WriteAllText(_path, JsonConvert.SerializeObject(invalid));

            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);

            Assert.That(restored.Session.Definition.Progression.Ranks[0].Id, Is.EqualTo("rookie"));
            Assert.That(restored.Session.Definition.Club.Tiers[0].LengthMultiplier, Is.EqualTo(1f));
            Assert.That(restored.InFlight.BatchId, Is.EqualTo(saved.InFlight.BatchId));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InvalidNumericTuningRecoversUncertainBatchFromValidBackup(bool retained)
        {
            var saved = State();
            saved.Write(_path);
            saved.Clone().Write(_path);
            string backup = File.ReadAllText(_path + ".bak");
            var invalid = saved.Clone();
            invalid.Session = PlayerSave.Copy(saved.Session);
            var definition = invalid.Session.Definition;
            if (retained)
            {
                definition = PlayerSave.Copy(saved.Session).Definition;
                definition.Version = definition.Manifest.Version = 2;
                invalid.Session.RetainedDefinitions = new[] { definition };
                definition.Club.Tiers[1].CoinsPrice = -1;
            }
            else definition.Progression.Ranks[1].MinimumLevel = 1;
            string damaged = JsonConvert.SerializeObject(invalid);
            File.WriteAllText(_path, damaged);

            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);

            Assert.That(restored.InFlight.BatchId, Is.EqualTo(saved.InFlight.BatchId));
            Assert.That(restored.Pending[0].Id, Is.EqualTo(saved.Pending[0].Id));
            Assert.That(restored.Values[SaveKeys.Coins.Name], Is.EqualTo(100));
            Assert.DoesNotThrow(() => PlayerSave.ValidateDefinitions(restored.Session));
            Assert.That(File.ReadAllText(_path), Is.EqualTo(damaged));
            Assert.That(File.ReadAllText(_path + ".bak"), Is.EqualTo(backup));
        }

        [Test]
        public void RemovedSessionRevisionDoesNotOverwriteUncertainJournals()
        {
            var saved = State();
            var document = JObject.FromObject(saved);
            document[nameof(PlayerSave.Session)]["Revision"] = saved.Revision;
            string previousFormat = document.ToString(Formatting.None);
            File.WriteAllText(_path, previousFormat);
            File.WriteAllText(_path + ".bak", previousFormat);
            byte[] original = File.ReadAllBytes(_path);

            Assert.Throws<JsonSerializationException>(() =>
                PlayerSave.Read(_path, saved.Environment, saved.PlayerId));

            Assert.That(File.ReadAllBytes(_path), Is.EqualTo(original));
            Assert.That(File.ReadAllBytes(_path + ".bak"), Is.EqualTo(original));
        }

        [Test]
        public void InvalidTuningInBothFilesPreservesCommandsForReview()
        {
            var saved = State();
            saved.Session.Definition.Progression.Ranks[0].Title = "";
            string damaged = JsonConvert.SerializeObject(saved);
            File.WriteAllText(_path, damaged);
            File.WriteAllText(_path + ".bak", damaged);

            var error = Assert.Throws<InvalidDataException>(() =>
                PlayerSave.Read(_path, saved.Environment, saved.PlayerId));

            Assert.That(error.InnerException, Is.InstanceOf<ArgumentException>());
            Assert.That(File.ReadAllText(_path), Is.EqualTo(damaged));
            Assert.That(File.ReadAllText(_path + ".bak"), Is.EqualTo(damaged));
        }

        [Test]
        public void QueuedAbilityRetainsItsIdAndRejectsChangedReplay()
        {
            var saved = State();
            saved.Pending[0].Kind = saved.InFlight.Commands[0].Kind = CommandKind.UseAbility;
            saved.Pending[0].AbilityId = saved.InFlight.Commands[0].AbilityId = "undo";
            saved.Write(_path);
            var restored = PlayerSave.Read(_path, saved.Environment, saved.PlayerId);
            Assert.That(restored.Pending[0].AbilityId, Is.EqualTo("undo"));
            Assert.That(restored.InFlight.Commands[0].AbilityId, Is.EqualTo("undo"));
            var changed = PlayerSave.Copy(restored.InFlight);
            changed.Commands[0].AbilityId = "magnet";

            Assert.Throws<InvalidDataException>(() => restored.Acknowledge(changed, Applied(restored)));
            Assert.That(restored.Pending.Count, Is.EqualTo(1));
            Assert.That(restored.Revision, Is.EqualTo(saved.Revision));
        }

        [Test]
        public void MalformedInFlightPayloadCannotReuseACommandIdWithDifferentEvidence()
        {
            var saved = State();
            saved.InFlight.Commands[0].CoinPickups++;
            File.WriteAllText(_path, JsonConvert.SerializeObject(saved));
            Assert.Throws<InvalidDataException>(() => PlayerSave.Read(_path, saved.Environment, saved.PlayerId));
            Assert.That(File.Exists(_path), Is.True);
        }

        [Test]
        public void NullQueuedCommandFailsBeforeItCanWedgeSync()
        {
            var saved = State();
            saved.Pending[0] = null;
            File.WriteAllText(_path, JsonConvert.SerializeObject(saved));
            Assert.Throws<InvalidDataException>(() => PlayerSave.Read(_path, saved.Environment, saved.PlayerId));
        }

        [Test]
        public void OversizedFileIsPreservedAndNeverDeserialized()
        {
            using (var file = File.Create(_path)) file.SetLength(5 * 1024 * 1024);
            Assert.Throws<InvalidDataException>(() => PlayerSave.Read(_path, "development", "player-a"));
            Assert.That(new FileInfo(_path).Length, Is.EqualTo(5 * 1024 * 1024));
        }

        internal static PlayerSave State()
        {
            string profile = "project/development/player-a";
            var saved = PlayerSave.New("development", "player-a");
            saved.Session = new SessionInfo
            {
                ProfileKey = profile, AccountId = RequestFingerprint.AccountId(profile),
                ConfigAssignmentHash = "original-assignment", AssignmentId = "assignment-id",
                Definition = Definition()
            };
            saved.Revision = 10;
            saved.Values[SaveKeys.Coins.Name] = 100;
            saved.Attempt = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = "main_01", RulesVersion = 1,
                AssignmentId = "assignment-id", ConfigAssignmentHash = "original-assignment"
            };
            var command = new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Win, RulesVersion = 1,
                AttemptId = saved.Attempt.Id, CourseId = "main_01", RemainingMoves = 3, CoinPickups = 1
            };
            saved.Pending.Add(PlayerSave.Copy(command));
            saved.InFlight = new ExecuteBatchRequest
            {
                BatchId = Guid.NewGuid().ToString("N"), ExpectedRevision = 10,
                Commands = new[] { PlayerSave.Copy(command) }
            };
            return saved;
        }

        internal static BatchResult Applied(PlayerSave saved) => new()
        {
            BatchId = saved.InFlight.BatchId, Status = CommandStatus.Applied, Revision = 11,
            Results = new[] { new CommandResult { Id = saved.Pending[0].Id, Status = CommandStatus.Applied } },
            Changes = new Dictionary<string, int> { [SaveKeys.Coins.Name] = 150 }
        };

        private static EconomyDefinition Definition() => new()
        {
            Version = 1,
            Manifest = new EconomyManifest
            {
                Version = 1, Progression = "golfie_progression_v1", Wins = "golfie_wins_v1",
                DailyGifts = "golfie_daily_gifts_v1", Club = "golfie_club_v1", Continue = "golfie_continue_v1",
                Abilities = new[] { "golfie_ability_undo_v1", "golfie_ability_magnet_v1" },
                CourseCatalogs = new[] { "golfie_courses_main_v1" },
                Catalogs = new[] { "golfie_catalog_main_v1" }
            },
            CourseCatalogs = new[] { new CourseCatalogDefinition
            {
                Id = "main",
                Courses = new[] { new CourseDefinition { Id = "main_01", Approved = true, MoveLimit = 5 } }
            } },
            Wins = new WinDefinition { CoinsByStars = new[] { 10, 20, 30 }, StickerSlots = 1, StickersPerPage = 1 },
            DailyGifts = new[] { new RewardDefinition { Coins = 10 } },
            Abilities = new[]
            {
                new AbilityDefinition { Id = "undo", Effect = AbilityEffect.Undo, CoinsPrice = 5,
                    InitialFreeUses = 2, WeeklyFreeUses = 3, MaxUsesPerAttempt = 4 },
                new AbilityDefinition { Id = "magnet", Effect = AbilityEffect.Magnet, CoinsPrice = 10,
                    InitialFreeUses = 1, WeeklyFreeUses = 1, MaxUsesPerAttempt = 1 }
            },
            Continue = new ContinueDefinition { ExtraMoves = 2, DiamondPrices = new[] { 1, 2 } },
            Progression = new ProgressionDefinition
            {
                InitialRequirement = 100, Growth = 50, MaximumRequirement = 800,
                Ranks = new[]
                {
                    new RankDefinition { Id = "rookie", Title = "Rookie", MinimumLevel = 1,
                        BadgeColor = new RgbaColor { R = 0.03f, G = 0.45f, B = 0.48f, A = 1f } },
                    new RankDefinition { Id = "challenger", Title = "Challenger", MinimumLevel = 2,
                        BadgeColor = new RgbaColor { R = 0.9f, G = 0.8f, B = 0.2f, A = 1f } }
                }
            },
            Club = new ClubDefinition
            {
                PortalTier = 1, WindFieldTier = 2, GoldTier = 2,
                Tiers = new[]
                {
                    new ClubTierDefinition { CoinsPrice = 0, LengthMultiplier = 1f, Bounces = 0 },
                    new ClubTierDefinition { CoinsPrice = 10, LengthMultiplier = 1.5f, Bounces = 1 },
                    new ClubTierDefinition { CoinsPrice = 20, LengthMultiplier = 2f, Bounces = 2 }
                }
            },
            Catalogs = new[] { new CatalogDefinition
            {
                Id = "main", Window = new SaleDefinition { Kind = SaleKind.Always },
                Items = new[] { new ItemDefinition
                {
                    USku = "com.theclub.golfie.coins",
                    Grants = new[] { new GrantDefinition { Key = "coins", Amount = 50, Limit = int.MaxValue } }
                } },
                Offers = new[] { new OfferDefinition
                {
                    CatalogListingId = "coin_bundle", USku = "com.theclub.golfie.coins", Kind = PurchaseKind.Iap,
                    Window = new SaleDefinition { Kind = SaleKind.Always }
                } }
            } }
        };
    }

    [Category("Unit")]
    public sealed class PlayerSaveCommandTests
    {
        [Test]
        public void LocalRoundRequiresAnOriginalPermitAndBoundedSlot()
        {
            var saved = PlayerSaveTests.State();
            saved.LocalAttempt = PlayerSave.Copy(saved.Attempt);
            Assert.Throws<InvalidDataException>(() => saved.Validate());
            saved.LocalPermitId = Guid.NewGuid().ToString("N");
            saved.LocalSlot = EconomyLimits.OfflineClaims;
            Assert.Throws<InvalidDataException>(() => saved.Validate());
            saved.LocalSlot = 0;
            Assert.DoesNotThrow(() => saved.Validate());
            saved.LocalAttempt = null;
            Assert.Throws<InvalidDataException>(() => saved.Validate());
        }

        [Test]
        public void ReplayAfterALaterSnapshotRemovesOnlyItsCommandsWithoutRollingBackProgress()
        {
            var saved = PlayerSaveTests.State();
            var response = PlayerSaveTests.Applied(saved);
            saved.Revision = 15;
            saved.Values[SaveKeys.Coins.Name] = 900;
            var currentAttempt = new AttemptData { Id = Guid.NewGuid().ToString("N"), CourseId = "main_01", RulesVersion = 1 };
            saved.Attempt = currentAttempt;
            var later = new GameCommand { Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.Abandon, RulesVersion = 1 };
            saved.Pending.Add(later);
            saved.Validate();

            var candidate = saved.Clone();
            candidate.Acknowledge(saved.InFlight, response);
            Assert.That(candidate.Revision, Is.EqualTo(15));
            Assert.That(candidate.Values[SaveKeys.Coins.Name], Is.EqualTo(900));
            Assert.That(candidate.Attempt.Id, Is.EqualTo(currentAttempt.Id));
            Assert.That(candidate.Pending.Count, Is.EqualTo(1));
            Assert.That(candidate.Pending[0].Id, Is.EqualTo(later.Id));
            Assert.That(candidate.InFlight, Is.Null);
            Assert.That(saved.Pending.Count, Is.EqualTo(2));
        }

        [Test]
        public void AcknowledgmentRequiresEveryResultAndTheExactSavedRequest()
        {
            var saved = PlayerSaveTests.State();
            var response = PlayerSaveTests.Applied(saved);
            response.Results[0].Status = CommandStatus.Rejected;
            Assert.Throws<InvalidDataException>(() => saved.Acknowledge(saved.InFlight, response));
            response.Results[0].Status = CommandStatus.Applied;
            response.Revision = 12;
            Assert.Throws<InvalidDataException>(() => saved.Acknowledge(saved.InFlight, response));
            response.Revision = 11;
            var changed = PlayerSave.Copy(saved.InFlight);
            changed.Commands[0].CoinPickups++;
            Assert.Throws<InvalidDataException>(() => saved.Acknowledge(changed, response));
            Assert.That(saved.Revision, Is.EqualTo(10));
            Assert.That(saved.Values[SaveKeys.Coins.Name], Is.EqualTo(100));
            Assert.That(saved.Pending.Count, Is.EqualTo(1));
        }

        [Test]
        public void AConfirmedResponseIsCopiedBeforeItsCallerCanChangeIt()
        {
            var saved = PlayerSaveTests.State();
            var response = PlayerSaveTests.Applied(saved);
            response.Offline = new OfflinePermit
            {
                Id = Guid.NewGuid().ToString("N"), RulesVersion = 1, Capacity = 6, NextSlot = 1
            };
            saved.Acknowledge(saved.InFlight, response);
            response.Offline.NextSlot = 5;
            response.Changes[SaveKeys.Coins.Name] = 999;
            Assert.That(saved.Offline.NextSlot, Is.EqualTo(1));
            Assert.That(saved.Values[SaveKeys.Coins.Name], Is.EqualTo(150));
        }

        [Test]
        public void RebaseRequiresAnUnconsumedResultAndNeverReplaysSpending()
        {
            var saved = PlayerSaveTests.State();
            Assert.That(saved.CanRebaseResults(saved.InFlight), Is.True);
            saved.Attempt = null;
            Assert.That(saved.CanRebaseResults(saved.InFlight), Is.False);
            saved.Pending[0].Kind = saved.InFlight.Commands[0].Kind = CommandKind.Buy;
            Assert.That(saved.CanRebaseResults(saved.InFlight), Is.False);
            saved.Pending[0].Kind = saved.InFlight.Commands[0].Kind = CommandKind.OfflineWin;
            saved.Offline = new OfflinePermit
            {
                Id = saved.Pending[0].AttemptId, RulesVersion = 1, Capacity = 6, NextSlot = 0
            };
            Assert.That(saved.CanRebaseResults(saved.InFlight), Is.True);
            saved.Offline.NextSlot = 1;
            Assert.That(saved.CanRebaseResults(saved.InFlight), Is.False);
        }

        [Test]
        public void RefreshedSessionKeepsOnlyLocallyReferencedValidatedVersions()
        {
            var saved = PlayerSaveTests.State();
            EconomyDefinition AtVersion(int version)
            {
                var definition = PlayerSave.Copy(saved.Session).Definition;
                definition.Version = definition.Manifest.Version = version;
                return definition;
            }
            var cachedTwo = AtVersion(2);
            var unusedFive = AtVersion(5);
            var current = AtVersion(3);
            var serverOne = AtVersion(1);
            var serverFour = AtVersion(4);
            saved.Session.RetainedDefinitions = new[] { cachedTwo, unusedFive };
            saved.Pending.Add(new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.OfflineWin,
                RulesVersion = 2, AttemptId = Guid.NewGuid().ToString("N"), CourseId = "main_01"
            });
            saved.Pending.Add(new GameCommand
            {
                Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.OfflineWin,
                RulesVersion = 99, AttemptId = Guid.NewGuid().ToString("N"), CourseId = "main_01"
            });
            var incoming = PlayerSave.Copy(saved.Session);
            incoming.Definition = current;
            incoming.RetainedDefinitions = new[] { current, serverOne, serverFour, serverOne };

            saved.RetainLocalDefinitions(incoming);

            Assert.That(incoming.RetainedDefinitions, Is.EqualTo(new[] { serverOne, serverFour, cachedTwo }));
            Assert.That(saved.InFlight.Commands[0].RulesVersion, Is.EqualTo(1));
            Assert.That(saved.Pending[1].RulesVersion, Is.EqualTo(2));
            Assert.That(saved.Pending[2].RulesVersion, Is.EqualTo(99),
                "An unknown claim version must not create a definition or gain local authority.");

            saved.Session = incoming;
            saved.Pending.Clear();
            saved.InFlight = null;
            var later = PlayerSave.Copy(incoming);
            later.RetainedDefinitions = Array.Empty<EconomyDefinition>();
            saved.RetainLocalDefinitions(later);
            Assert.That(later.RetainedDefinitions, Is.Empty, "Resolved local claims must not retain old versions.");
        }

        [Test]
        public void CandidateOwnsMutableQueuesButSharesOnlyTheCanonicalReadOnlySession()
        {
            var saved = PlayerSaveTests.State();
            saved.Attempt.AbilityUses["undo"] = 1;
            var candidate = saved.Clone();
            Assert.That(candidate.Session, Is.SameAs(saved.Session));
            candidate.Values[SaveKeys.Coins.Name] = 5;
            candidate.Pending[0].CoinPickups = 8;
            candidate.InFlight.Commands[0].CoinPickups = 8;
            candidate.Attempt.Continues = 3;
            candidate.Attempt.AbilityUses["undo"] = 2;
            Assert.That(saved.Attempt.AbilityUses["undo"], Is.EqualTo(1));
            Assert.That(saved.Values[SaveKeys.Coins.Name], Is.EqualTo(100));
            Assert.That(saved.Pending[0].CoinPickups, Is.EqualTo(1));
            Assert.That(saved.InFlight.Commands[0].CoinPickups, Is.EqualTo(1));
            Assert.That(saved.Attempt.Continues, Is.Zero);
        }

        [Test]
        public void PublicSessionCopyCannotMutateCanonicalRulesOrRetainedVersions()
        {
            var saved = PlayerSaveTests.State();
            saved.Session.RetainedDefinitions = new[] { PlayerSave.Copy(saved.Session).Definition };
            var view = PlayerSave.Copy(saved.Session);
            Assert.That(view.Definition.CourseCatalogs, Is.Not.SameAs(saved.Session.Definition.CourseCatalogs));
            Assert.That(view.Definition.CourseCatalogs[0], Is.Not.SameAs(saved.Session.Definition.CourseCatalogs[0]));
            Assert.That(view.Definition.CourseCatalogs[0].Courses, Is.Not.SameAs(saved.Session.Definition.CourseCatalogs[0].Courses));
            Assert.That(view.Definition.DailyGifts, Is.Not.SameAs(saved.Session.Definition.DailyGifts));
            Assert.That(view.Definition.Progression.Ranks, Is.Not.SameAs(saved.Session.Definition.Progression.Ranks));
            Assert.That(view.Definition.Club.Tiers, Is.Not.SameAs(saved.Session.Definition.Club.Tiers));
            Assert.That(view.Definition.Catalogs[0].Items[0].Grants, Is.Not.SameAs(saved.Session.Definition.Catalogs[0].Items[0].Grants));
            view.ProfileKey = "another-player";
            view.RequiresIntegrity = false;
            view.Definition.CourseCatalogs[0].Id = "changed";
            view.Definition.CourseCatalogs[0].Courses[0].MoveLimit = 999;
            view.RetainedDefinitions[0].CourseCatalogs[0].Id = "changed-retained";
            view.RetainedDefinitions[0].CourseCatalogs[0].Courses[0].MoveLimit = 777;
            view.Definition.Wins.CoinsByStars[0] = 999;
            view.Definition.DailyGifts[0].Coins = 999;
            view.Definition.Abilities[0].CoinsPrice = 999;
            view.Definition.Abilities[1].CoinsPrice = 999;
            view.Definition.Continue.DiamondPrices[0] = 999;
            view.Definition.Progression.InitialRequirement = 999;
            view.Definition.Progression.Growth = 999;
            view.Definition.Progression.MaximumRequirement = 999;
            view.Definition.Progression.Ranks[0].Id = "changed";
            view.Definition.Progression.Ranks[0].MinimumLevel = 999;
            view.Definition.Club.PortalTier = 999;
            view.Definition.Club.WindFieldTier = 999;
            view.Definition.Club.GoldTier = 999;
            view.Definition.Club.Tiers[1].CoinsPrice = 999;
            view.Definition.Club.Tiers[1].LengthMultiplier = 999;
            view.Definition.Club.Tiers[1].Bounces = 999;
            view.Definition.Catalogs[0].Items[0].Grants[0].Amount = 999;
            view.Definition.Catalogs[0].Offers[0].Window.Kind = SaleKind.Closed;
            view.Definition.Catalogs[0].Window.Kind = SaleKind.Closed;
            view.Definition.Manifest.Progression = "changed";
            view.Definition.Manifest.Abilities[0] = "changed";
            view.Definition.Manifest.CourseCatalogs[0] = "changed";
            view.Definition.Manifest.Catalogs[0] = "changed";
            view.RetainedDefinitions[0].Catalogs[0].Items[0].Grants[0].Amount = 999;
            view.RetainedDefinitions[0].Club.Tiers[1].CoinsPrice = 999;
            view.RetainedDefinitions[0].Progression.Ranks[0].MinimumLevel = 999;
            Assert.That(saved.Session.ProfileKey, Is.EqualTo("project/development/player-a"));
            Assert.That(saved.Session.RequiresIntegrity, Is.True);
            Assert.That(saved.Session.Definition.CourseCatalogs[0].Id, Is.EqualTo("main"));
            Assert.That(saved.Session.Definition.CourseCatalogs[0].Courses[0].MoveLimit, Is.EqualTo(5));
            Assert.That(saved.Session.RetainedDefinitions[0].CourseCatalogs[0].Id, Is.EqualTo("main"));
            Assert.That(saved.Session.RetainedDefinitions[0].CourseCatalogs[0].Courses[0].MoveLimit, Is.EqualTo(5));
            Assert.That(saved.Session.Definition.Wins.CoinsByStars[0], Is.EqualTo(10));
            Assert.That(saved.Session.Definition.DailyGifts[0].Coins, Is.EqualTo(10));
            Assert.That(saved.Session.Definition.Abilities[0].CoinsPrice, Is.EqualTo(5));
            Assert.That(saved.Session.Definition.Abilities[1].CoinsPrice, Is.EqualTo(10));
            Assert.That(saved.Session.Definition.Continue.DiamondPrices[0], Is.EqualTo(1));
            Assert.That(saved.Session.Definition.Progression.InitialRequirement, Is.EqualTo(100));
            Assert.That(saved.Session.Definition.Progression.Growth, Is.EqualTo(50));
            Assert.That(saved.Session.Definition.Progression.MaximumRequirement, Is.EqualTo(800));
            Assert.That(saved.Session.Definition.Progression.Ranks[0].Id, Is.EqualTo("rookie"));
            Assert.That(saved.Session.Definition.Progression.Ranks[0].MinimumLevel, Is.EqualTo(1));
            Assert.That(saved.Session.Definition.Club.PortalTier, Is.EqualTo(1));
            Assert.That(saved.Session.Definition.Club.WindFieldTier, Is.EqualTo(2));
            Assert.That(saved.Session.Definition.Club.GoldTier, Is.EqualTo(2));
            Assert.That(saved.Session.Definition.Club.Tiers[1].CoinsPrice, Is.EqualTo(10));
            Assert.That(saved.Session.Definition.Club.Tiers[1].LengthMultiplier, Is.EqualTo(1.5f));
            Assert.That(saved.Session.Definition.Club.Tiers[1].Bounces, Is.EqualTo(1));
            Assert.That(saved.Session.Definition.Catalogs[0].Items[0].Grants[0].Amount, Is.EqualTo(50));
            Assert.That(saved.Session.Definition.Catalogs[0].Offers[0].Window.Kind, Is.EqualTo(SaleKind.Always));
            Assert.That(saved.Session.Definition.Catalogs[0].Window.Kind, Is.EqualTo(SaleKind.Always));
            Assert.That(saved.Session.Definition.Manifest.Progression, Is.EqualTo("golfie_progression_v1"));
            Assert.That(saved.Session.Definition.Manifest.Abilities[0], Is.EqualTo("golfie_ability_undo_v1"));
            Assert.That(saved.Session.Definition.Manifest.CourseCatalogs[0], Is.EqualTo("golfie_courses_main_v1"));
            Assert.That(saved.Session.Definition.Manifest.Catalogs[0], Is.EqualTo("golfie_catalog_main_v1"));
            Assert.That(saved.Session.RetainedDefinitions[0].Catalogs[0].Items[0].Grants[0].Amount, Is.EqualTo(50));
            Assert.That(saved.Session.RetainedDefinitions[0].Club.Tiers[1].CoinsPrice, Is.EqualTo(10));
            Assert.That(saved.Session.RetainedDefinitions[0].Progression.Ranks[0].MinimumLevel, Is.EqualTo(1));
        }
    }
}
