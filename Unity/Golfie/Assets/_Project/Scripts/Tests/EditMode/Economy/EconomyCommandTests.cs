using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Courses;
using Golfie.Save;
using NUnit.Framework;
using UnityEditor;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public sealed class EconomyCommandTests
    {
        [TestCase(CommandKind.Win, null)]
        [TestCase(CommandKind.Abandon, null)]
        [TestCase(CommandKind.UseAbility, "undo")]
        [TestCase(CommandKind.UseAbility, "magnet")]
        [TestCase(CommandKind.Continue, null)]
        public async Task RoundCommandsKeepTheirOriginalRulesAfterAnAssignmentChange(CommandKind kind, string abilityId)
        {
            var retained = EconomyConfigTests.LoadDefinition();
            var active = EconomyConfigTests.LoadDefinition();
            active.Manifest.Version = ++active.Version;
            var attempt = new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), CourseId = retained.CourseCatalogs[0].Courses[0].Id,
                RulesVersion = retained.Version
            };
            var save = new CapturingSave(new SessionInfo
            {
                Definition = active, RetainedDefinitions = new[] { retained }
            }, attempt);
            using var economy = Create(save);

            if (kind == CommandKind.Win) await economy.CompleteAsync(1, 0, 0);
            else if (kind == CommandKind.Abandon) await economy.AbandonAsync();
            else if (kind == CommandKind.Continue) await economy.ContinueAsync();
            else await economy.UseAbilityAsync(abilityId);

            Assert.That(economy.Config.Definition.Version, Is.Not.EqualTo(attempt.RulesVersion));
            Assert.That(save.Submitted, Is.Not.Null);
            Assert.That(save.Submitted.Kind, Is.EqualTo(kind));
            Assert.That(save.Submitted.RulesVersion, Is.EqualTo(attempt.RulesVersion));
            Assert.That(save.Submitted.AttemptId, Is.EqualTo(attempt.Id));
            Assert.That(save.Submitted.CourseId, Is.EqualTo(attempt.CourseId));
            Assert.That(save.Submitted.AbilityId, Is.EqualTo(abilityId));
            Assert.That(save.AttemptReads, Is.EqualTo(1), "The save returns a detached attempt; capture it once.");
        }

        [Test]
        public async Task AbandonReturnsTheOfflineSaveRejectionWhileSyncing()
        {
            var definition = EconomyConfigTests.LoadDefinition();
            var rejected = new CommandResult { Status = CommandStatus.Rejected, Reason = "Sync in progress." };
            var save = new CapturingSave(new SessionInfo { Definition = definition },
                new AttemptData { Id = Guid.NewGuid().ToString("N"), CourseId = definition.CourseCatalogs[0].Courses[0].Id,
                    RulesVersion = definition.Version })
            {
                AbandonResult = rejected
            };
            using var economy = Create(save);

            Assert.That(save.IsSyncing, Is.True);
            Assert.That(await economy.AbandonAsync(), Is.SameAs(rejected));
        }

        [Test]
        public async Task WalletPurchaseRejectsAnOfferFromAnEarlierAssignment()
        {
            var definition = EconomyConfigTests.LoadDefinition();
            var catalog = definition.Catalogs.First(value => value.Offers.Any(offer => offer.Kind == PurchaseKind.Wallet));
            var current = catalog.Offers.First(offer => offer.Kind == PurchaseKind.Wallet);
            catalog.Window = new SaleDefinition();
            current.Window = new SaleDefinition();
            var earlier = new OfferDefinition
            {
                CatalogListingId = current.CatalogListingId, USku = current.USku,
                Kind = current.Kind, CoinsPrice = 1
            };
            var save = new CapturingSave(new SessionInfo { Definition = definition }, null);
            using var economy = Create(save);

            Assert.That(economy.GetOfferAvailability(earlier), Is.EqualTo(OfferAvailability.Closed));
            Assert.That((await economy.BuyAsync(earlier)).Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(save.Submitted, Is.Null);
            Assert.That((await economy.BuyAsync(current)).Status, Is.EqualTo(CommandStatus.Applied));
            Assert.That(save.Submitted.CatalogListingId, Is.EqualTo(current.CatalogListingId));
            Assert.That(save.Submitted.RulesVersion, Is.EqualTo(definition.Version));
            Assert.That(save.Submitted.AttemptId, Is.Null);
            Assert.That(save.Submitted.CourseId, Is.Null);
        }

        [Test]
        public void RepeatedSessionNotificationsReuseIndexesAndReplacementSnapshotsRebuildThem()
        {
            var session = new SessionInfo { Definition = EconomyConfigTests.LoadDefinition() };
            var save = new CapturingSave(session, null);
            using var economy = Create(save);
            var index = economy.Config.CurrentIndex;
            var course = economy.Courses[0];

            save.Assign(session);

            Assert.That(economy.Config.CurrentIndex, Is.SameAs(index));
            Assert.That(economy.Courses[0], Is.SameAs(course));
            var replacement = new SessionInfo { Definition = EconomyConfigTests.LoadDefinition() };
            replacement.Definition.CourseCatalogs[0].Courses[0].MoveLimit++;
            save.Assign(replacement);

            Assert.That(economy.Config.CurrentIndex, Is.Not.SameAs(index));
            Assert.That(economy.Config.CurrentIndex.Definition, Is.SameAs(replacement.Definition));
            Assert.That(economy.Courses[0], Is.Not.SameAs(course));
            Assert.That(economy.Courses[0].MoveLimit, Is.EqualTo(course.MoveLimit + 1));
        }

        [TestCase(false, 0, false, false)]
        [TestCase(true, 1, false, false)]
        [TestCase(true, 0, true, false)]
        [TestCase(true, 0, false, true)]
        public void OpenOffersRemainBrowseableWhenSpendingIsUnavailable(
            bool online, int pending, bool activeRound, bool fullInventory)
        {
            var definition = EconomyConfigTests.LoadDefinition();
            var catalog = definition.Catalogs.First(value => value.Offers.Any(offer => offer.Kind == PurchaseKind.Wallet));
            var offer = catalog.Offers.First(value => value.Kind == PurchaseKind.Wallet);
            catalog.Window = new SaleDefinition();
            offer.Window = new SaleDefinition();
            var save = new CapturingSave(new SessionInfo { Definition = definition }, activeRound ? new AttemptData() : null)
            {
                IsOnline = online, PendingCount = pending
            };
            using var economy = Create(save);
            if (fullInventory)
                foreach (var grant in economy.Config.FindItemDefinition(offer.USku).Grants)
                    save.Values[grant.Key] = grant.Limit;

            Assert.That(economy.GetOfferAvailability(offer), Is.EqualTo(OfferAvailability.BrowseOnly));
        }

        [Test]
        public void OfferAvailabilityHonorsCatalogAndOfferWindowBoundaries()
        {
            var definition = EconomyConfigTests.LoadDefinition();
            var catalog = definition.Catalogs.First(value => value.Offers.Any(offer => offer.Kind == PurchaseKind.Wallet));
            var offer = catalog.Offers.First(value => value.Kind == PurchaseKind.Wallet);
            const long opens = 2_000_000_000;
            catalog.Window = new SaleDefinition { Kind = SaleKind.Scheduled, StartsAt = opens, DurationSeconds = 100 };
            offer.Window = new SaleDefinition { Kind = SaleKind.Scheduled, StartsAt = opens + 10, DurationSeconds = 200 };
            var save = new CapturingSave(new SessionInfo { Definition = definition }, null) { UnixTime = opens + 9 };
            using var economy = Create(save);

            Assert.That(economy.GetOfferAvailability(offer), Is.EqualTo(OfferAvailability.Closed));
            save.UnixTime = opens + 10;
            Assert.That(economy.GetOfferAvailability(offer), Is.EqualTo(OfferAvailability.Purchasable));
            save.UnixTime = opens + 100;
            Assert.That(economy.GetOfferAvailability(offer), Is.EqualTo(OfferAvailability.Closed));
        }

        [Test]
        public async Task NonRoundCommandsUseTheCurrentVersionWithoutAttemptData()
        {
            var definition = EconomyConfigTests.LoadDefinition();
            var save = new CapturingSave(new SessionInfo { Definition = definition }, new AttemptData
            {
                Id = "old-attempt", RulesVersion = definition.Version - 1, CourseId = definition.CourseCatalogs[0].Courses[0].Id
            });
            using var economy = Create(save);

            await economy.ClaimDailyGiftAsync();
            Assert.That(save.Submitted.Kind, Is.EqualTo(CommandKind.DailyGift));
            Assert.That(save.Submitted.RulesVersion, Is.EqualTo(definition.Version));
            Assert.That(save.Submitted.AttemptId, Is.Null);
            Assert.That(save.Submitted.CourseId, Is.Null);
            Assert.That(save.AttemptReads, Is.Zero);
        }

        [Test]
        public async Task UnknownAbilityNeverEntersTheCommandQueue()
        {
            var definition = EconomyConfigTests.LoadDefinition();
            var save = new CapturingSave(new SessionInfo { Definition = definition }, new AttemptData
            {
                Id = "round", RulesVersion = definition.Version, CourseId = definition.CourseCatalogs[0].Courses[0].Id
            });
            using var economy = Create(save);

            Assert.That((await economy.UseAbilityAsync("unassigned")).Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(save.Submitted, Is.Null);
        }

        [Test]
        public async Task BundledDefaultsDoNotAuthorizeSpendingOrRewardedRounds()
        {
            var save = new CapturingSave(null, null);
            using var economy = Create(save);

            Assert.That(economy.Config.Definition, Is.Not.Null);
            Assert.That(economy.CanSpend, Is.False);
            Assert.That((await economy.ClaimDailyGiftAsync()).Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That((await economy.BeginAsync(economy.Courses[0].Id)).Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(save.Submitted, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task UnapprovedAssignedCourseNeverStartsAnOnlineOrOfflineRound(bool offline)
        {
            var definition = EconomyConfigTests.LoadDefinition();
            definition.CourseCatalogs[0].Courses[0].Approved = false;
            var save = new CapturingSave(new SessionInfo { Definition = definition }, null)
            {
                IsOnline = !offline,
                Permit = new OfflinePermit
                {
                    Id = Guid.NewGuid().ToString("N"), RulesVersion = definition.Version, Capacity = 6,
                    ExpiresAt = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()
                }
            };
            using var economy = Create(save);

            var result = await economy.BeginAsync(economy.Courses[0].Id);

            Assert.That(result.Status, Is.EqualTo(CommandStatus.Rejected));
            Assert.That(save.Submitted, Is.Null);
            Assert.That(save.OfflineCourseId, Is.Null, "A known-invalid round must not reserve an offline slot.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task OfflineCourseApprovalComesFromThePinnedPermitVersion(bool permitApproved)
        {
            var retained = EconomyConfigTests.LoadDefinition();
            retained.CourseCatalogs[0].Courses[0].Approved = permitApproved;
            var active = EconomyConfigTests.LoadDefinition();
            active.Manifest.Version = ++active.Version;
            active.CourseCatalogs[0].Courses[0].Approved = !permitApproved;
            var save = new CapturingSave(new SessionInfo
            {
                Definition = active, RetainedDefinitions = new[] { retained }
            }, null)
            {
                IsOnline = false,
                Permit = new OfflinePermit
                {
                    Id = Guid.NewGuid().ToString("N"), RulesVersion = retained.Version, Capacity = 6,
                    ExpiresAt = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()
                }
            };
            using var economy = Create(save);

            var result = await economy.BeginAsync(economy.Courses[0].Id);

            Assert.That(result.Status, Is.EqualTo(permitApproved ? CommandStatus.Applied : CommandStatus.Rejected));
            Assert.That(save.OfflineCourseId, Is.EqualTo(permitApproved ? retained.CourseCatalogs[0].Courses[0].Id : null));
            Assert.That(save.Submitted, Is.Null);
        }

        [TestCase(false, 0, false, false)]
        [TestCase(true, 0, false, true)]
        [TestCase(true, 1, false, false)]
        [TestCase(true, 0, true, false)]
        public async Task OfflinePermitsAdoptNewAssignmentsAfterPendingWorkFinishes(
            bool assignmentChanged, int pendingCount, bool activeRound, bool shouldRenew)
        {
            var retained = EconomyConfigTests.LoadDefinition();
            var active = EconomyConfigTests.LoadDefinition();
            if (assignmentChanged) active.Manifest.Version = ++active.Version;
            var save = new CapturingSave(new SessionInfo
            {
                Definition = active,
                RetainedDefinitions = assignmentChanged ? new[] { retained } : Array.Empty<EconomyDefinition>()
            }, activeRound ? new AttemptData
            {
                Id = Guid.NewGuid().ToString("N"), RulesVersion = retained.Version,
                CourseId = retained.CourseCatalogs[0].Courses[0].Id
            } : null)
            {
                PendingCount = pendingCount,
                Permit = new OfflinePermit
                {
                    Id = Guid.NewGuid().ToString("N"), RulesVersion = retained.Version,
                    Capacity = 6, ExpiresAt = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()
                }
            };
            using var economy = Create(save);

            await economy.PrepareOfflineAsync();

            if (shouldRenew)
            {
                Assert.That(save.Submitted, Is.Not.Null);
                Assert.That(save.Submitted.Kind, Is.EqualTo(CommandKind.PrepareOffline));
                Assert.That(save.Submitted.RulesVersion, Is.EqualTo(active.Version));
            }
            else Assert.That(save.Submitted, Is.Null);
        }

        private static EconomyService Create(CapturingSave save) => new(
            AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset"),
            AssetDatabase.LoadAssetAtPath<CourseCatalog>("Assets/_Project/Data/Config/CourseCatalog.asset"), save);

        private sealed class CapturingSave : ISaveService
        {
            private readonly AttemptData _attempt;

            public CapturingSave(SessionInfo session, AttemptData attempt)
            {
                Session = session;
                _attempt = attempt;
            }

            public GameCommand Submitted { get; private set; }
            public int AttemptReads { get; private set; }
            public string PlayerId => "command-test";
            public SessionInfo Session { get; private set; }
            public long UnixTime { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            public long EstimatedServerUnixTime => UnixTime;
            public AttemptData ActiveAttempt { get { AttemptReads++; return _attempt; } }
            public bool IsOnline { get; set; } = true;
            public OfflinePermit Permit { get; set; }
            public string OfflineCourseId { get; private set; }
            public bool IsSyncing => HasOfflineAttempt;
            public bool NeedsReview => false;
            public bool HasOfflineAttempt => AbandonResult != null;
            public int PendingCount { get; set; }
            public string SyncMessage => string.Empty;
            public Dictionary<string, int> Values { get; } = new(StringComparer.Ordinal);
            public T Load<T>(SaveKey<T> key)
            {
                if (key.Name == SaveKeys.Offline.Name) return (T)(object)Permit;
                if (Values.TryGetValue(key.Name, out int value)) return (T)(object)value;
                return key.Name == SaveKeys.Coins.Name || key.Name == SaveKeys.Diamonds.Name
                    ? (T)(object)100000 : key.DefaultValue;
            }
            public event Action ProgressChanged { add { } remove { } }
            public event Action StatusChanged { add { } remove { } }
            public event Action SessionChanged;
            public event Action<GameCommand[], BatchResult> CommandsApplied { add { } remove { } }

            public void Assign(SessionInfo session)
            {
                Session = session;
                SessionChanged?.Invoke();
            }

            public Task<CommandResult> SubmitAsync(GameCommand command)
            {
                Submitted = command;
                return Task.FromResult(new CommandResult { Id = command.Id, Status = CommandStatus.Applied });
            }

            public Task OpenSessionAsync() => throw new NotSupportedException();
            public Task RefreshAsync() => throw new NotSupportedException();
            public Task FlushAsync() => throw new NotSupportedException();
            public Task<CommandResult> BeginOfflineAsync(string courseId)
            {
                OfflineCourseId = courseId;
                return Task.FromResult(new CommandResult { Status = CommandStatus.Applied });
            }
            public Task<CommandResult> CompleteOfflineAsync(GameCommand command) => throw new NotSupportedException();
            public Task<CommandResult> AbandonOfflineAsync() =>
                Task.FromResult(AbandonResult ?? throw new NotSupportedException());
            public CommandResult AbandonResult { get; set; }
            public Task DiscardPendingAsync() => throw new NotSupportedException();
            public void Dispose() { }
        }
    }
}
