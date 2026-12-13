using System;
using System.Collections.Generic;
using System.IO;
using Golfie.Contracts;
using NUnit.Framework;

namespace Golfie.Save.Tests
{
    [Category("Unit")]
    public sealed class PlayerSaveTests
    {
        [TestCase(CommandKind.OfflineWin, 0, true)]
        [TestCase(CommandKind.OfflineWin, 1, false)]
        [TestCase(CommandKind.Buy, 0, false)]
        public void NewerSessionWithoutReceiptOnlyRebasesAnUnconsumedResult(CommandKind kind, int used, bool rebase)
        {
            var command = Claim(0);
            command.Kind = kind;
            command.RulesVersion = "assigned";
            var save = new PlayerSave { Session = new SessionInfo { ProfileKey = "project/environment/player" } };
            save.Pending.Add(command);
            var request = save.PrepareBatch();
            save.AcceptSession(new SessionInfo
            {
                ProfileKey = save.Session.ProfileKey, RevisionAtOpen = 2, Progress = new Dictionary<string, int>(),
                Definition = new EconomyDefinition { Version = command.RulesVersion },
                Offline = new OfflinePermit
                {
                    Id = command.AttemptId, RulesVersion = command.RulesVersion, Capacity = 6, NextSlot = used, ExpiresAt = 100
                }
            });

            Assert.That(save.Pending[0].Id, Is.EqualTo(command.Id));
            Assert.That(save.Conflict == null, Is.EqualTo(rebase));
            Assert.That(save.InFlight.Id != request.BatchId, Is.EqualTo(rebase));
            Assert.That(save.InFlight.Revision, Is.EqualTo(rebase ? 2 : 0));
        }

        [Test]
        public void AdSettlementRetiresOnlyResolvedTicketsWithTheCommittedCheckpoint()
        {
            var save = new PlayerSave
            {
                AdTickets = new() { [AdPlacement.Win] = "paid", [AdPlacement.Gift] = "expired", [AdPlacement.Shop] = "pending" }
            };
            var next = save.Candidate();
            next.AcceptSession(new SessionInfo
            {
                RevisionAtOpen = 8, Progress = new() { [SaveKeys.Coins.Name] = 100 },
                AdReceipts = new() { [AdPlacement.Win] = new AdReceipt { Revision = 7 }, [AdPlacement.Gift] = default }
            });
            Assert.That(save.AdTickets, Has.Count.EqualTo(3));
            Assert.That(next.AdTickets.Keys, Is.EquivalentTo(new[] { AdPlacement.Shop }));
            Assert.That(next.Session.AdReceipts, Is.Null);
            Assert.That(next.Values[SaveKeys.Coins.Name], Is.EqualTo(100));
        }

        [Test]
        public void ReplayedReceiptRemovesOnlyTheSentPrefixAndKeepsNewerBalances()
        {
            var first = Claim(0);
            var save = new PlayerSave { Session = new SessionInfo { ProfileKey = "project/environment/player" } };
            save.Pending.Add(first);
            var request = save.PrepareBatch();
            save.Pending.Add(Claim(1));
            save.Revision = 2;
            save.Values[SaveKeys.Coins.Name] = 150;
            var next = save.Candidate();
            next.Acknowledge(Receipt(request));

            Assert.That(next.Pending.Count, Is.EqualTo(1));
            Assert.That(next.Pending[0].OfflineSlot, Is.EqualTo(1));
            Assert.That(next.Values[SaveKeys.Coins.Name], Is.EqualTo(150));
            Assert.That(next.Revision, Is.EqualTo(2));
            Assert.That(save.Pending.Count, Is.EqualTo(2));
            Assert.That(save.InFlight.Id, Is.EqualTo(request.BatchId));
        }

        [Test]
        public void NewerRevisionStillLetsTheServerSettleEachOfflineCourse()
        {
            var save = new PlayerSave { Session = new SessionInfo { ProfileKey = "project/environment/player" } };
            save.Pending.Add(Claim(0));
            save.Pending.Add(Claim(1));
            var stale = save.PrepareBatch();
            save.AcceptSession(new SessionInfo
            {
                ProfileKey = save.Session.ProfileKey, RevisionAtOpen = 1, Progress = new Dictionary<string, int>(),
                Definition = new EconomyDefinition { Version = "event_area_updated" },
                Offline = new OfflinePermit
                {
                    Id = stale.Commands[0].AttemptId, RulesVersion = "original", Capacity = 6, ExpiresAt = 100
                }
            });

            var request = save.Request();
            Assert.That(request.BatchId, Is.Not.EqualTo(stale.BatchId));
            Assert.That(request.Commands, Is.EqualTo(stale.Commands));
            var result = Receipt(request);
            result.Results[0].Status = CommandStatus.Rejected;
            result.Results[0].Reason = "rules_changed";
            var next = save.Candidate();
            next.Acknowledge(result);

            Assert.That(next.Values[SaveKeys.Coins.Name], Is.EqualTo(50));
            Assert.That(next.Pending, Is.Empty);
            Assert.That(next.IneligibleWins, Is.EqualTo(1));
            Assert.That(next.InFlight, Is.Null);
            Assert.That(save.Values, Is.Empty);
        }

        [Test]
        public void UnrelatedReceiptCannotConsumeAnUncertainRequest()
        {
            var save = new PlayerSave { Session = new SessionInfo { ProfileKey = "project/environment/player" } };
            save.Pending.Add(Claim(0));
            var request = save.PrepareBatch();
            var result = Receipt(request);
            result.Results[0].Id = Guid.NewGuid().ToString("N");

            Assert.Throws<InvalidDataException>(() => save.Acknowledge(result));
            Assert.That(save.InFlight.Id, Is.EqualTo(request.BatchId));
            Assert.That(save.Values, Is.Empty);
        }

        private static GameCommand Claim(int slot) => new()
        {
            Id = Guid.NewGuid().ToString("N"), Kind = CommandKind.OfflineWin,
            CourseId = slot == 0 ? "event" : "core", RulesVersion = "original",
            AttemptId = "b5caab5efec544bf8be73a188c715ab6", OfflineSlot = slot
        };

        private static BatchResult Receipt(ExecuteBatchRequest request) => new()
        {
            BatchId = request.BatchId, Revision = request.ExpectedRevision + 1, Status = CommandStatus.Applied,
            Changes = new Dictionary<string, int> { [SaveKeys.Coins.Name] = 50 },
            Results = Array.ConvertAll(request.Commands, command =>
                new CommandResult { Id = command.Id, Status = CommandStatus.Applied })
        };
    }
}
