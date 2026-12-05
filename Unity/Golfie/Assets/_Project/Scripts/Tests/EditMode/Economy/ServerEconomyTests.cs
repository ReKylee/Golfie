using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Golfie.Courses;
using Golfie.Save;
using NUnit.Framework;
using UnityEditor;

namespace Golfie.Economy.Tests
{
    [Category("Integration")]
    public class ServerEconomyTests : IWalletServer
    {
        private string _directory;
        private Economy _rules;
        private CourseCatalog _courses;
        private ProfileSaveService _remote, _device;
        private LocalEconomyService _authority;
        private ServerEconomyService _client;
        private bool _disconnected, _loseReply;
        public string PlayerId => "test/account/one";

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "golfie-sync-" + Guid.NewGuid());
            _rules = AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset").Economy;
            _courses = CourseCatalog.CreateDefault();
            _disconnected = _loseReply = false;
            _remote = new ProfileSaveService(_directory, PlayerId, demo: true);
            _authority = new LocalEconomyService(_rules, _courses, _remote);
            Reopen();
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_directory, true);

        private void Reopen()
        {
            _device = new ProfileSaveService(_directory, PlayerId);
            _client = new ServerEconomyService(_rules, _courses, _device, this, allowProvisional: true);
        }

        public Task<(int RulesVersion, EconomyReceipt Receipt, Dictionary<string, int> Values)> ReadAsync()
        {
            if (_disconnected) throw new IOException();
            var values = new Dictionary<string, int> { [SaveKeys.Coins.Name] = _remote.Load(SaveKeys.Coins) };
            return Task.FromResult((_rules.Version, _remote.Confirmed, values));
        }

        public async Task<EconomyReceipt> SendAsync(EconomyRequest request)
        {
            if (_disconnected) throw new IOException();
            var receipt = await _authority.ExecuteAsync(request);
            if (_loseReply) throw new IOException();
            return receipt;
        }

        private EconomyRequest Begin(int index = 0) =>
            EconomyRequest.Begin(_rules, _device.Load(SaveKeys.LastReceipt), _courses[index]);

        private EconomyRequest Win() => EconomyRequest.Win(_device.Load(SaveKeys.LastReceipt), 0, 0, 0);

        [TestCase(false)]
        [TestCase(true)]
        public async Task OfflineWinsSurviveRestartAndRenewAfterTheLastConfirmation(bool reconnectDuringLastAttempt)
        {
            await _client.SyncAsync();
            var batch = _device.Confirmed.Offline.Id;
            _disconnected = true;
            Assert.That((await _client.ExecuteAsync(Begin(1))).Status, Is.EqualTo(EconomyStatus.Rejected));
            for (int i = 0; i < OfflineBatch.Capacity; i++)
            {
                Assert.That((await _client.ExecuteAsync(Begin())).Status, Is.EqualTo(EconomyStatus.Applied));
                Reopen();
                if (reconnectDuringLastAttempt && i == OfflineBatch.Capacity - 1) break;
                Assert.That((await _client.ExecuteAsync(Win())).Status, Is.EqualTo(EconomyStatus.Pending));
            }
            if (!reconnectDuringLastAttempt)
            {
                Assert.That((await _client.ExecuteAsync(Begin())).Status, Is.EqualTo(EconomyStatus.Rejected));
                Assert.That((await _client.ExecuteAsync(EconomyRequest.DailyGift(_rules, _device.Confirmed))).Status,
                    Is.EqualTo(EconomyStatus.Rejected));
            }
            Assert.That(_device.Load(SaveKeys.Coins), Is.Zero);
            _disconnected = false;
            await _client.SyncAsync();
            if (reconnectDuringLastAttempt)
                Assert.That((await _client.ExecuteAsync(Win())).Status, Is.EqualTo(EconomyStatus.Applied));
            Assert.That(_device.Pending, Is.Empty);
            Assert.That(_device.Load(SaveKeys.Coins), Is.EqualTo(OfflineBatch.Capacity * _rules.WinRewards.Coins.OneStar.Amount));
            Assert.That(_device.Confirmed.Offline.Id, Is.Not.EqualTo(batch));
        }

        [Test]
        public async Task MissingQueuedTicketBlocksFurtherOfflineStarts()
        {
            await _client.SyncAsync();
            _disconnected = true;
            var head = _device.Confirmed;
            var second = new EconomyRequest(Guid.NewGuid(), head.Revision, _rules.Version,
                EconomyAction.OfflineWin, head.Offline.Ticket(1), _courses[0].Id);
            _device.Store(head, null, new[] { second }, default);
            Assert.That((await _client.ExecuteAsync(Begin())).Status, Is.EqualTo(EconomyStatus.Rejected));
            Assert.That(_device.Pending.Count, Is.EqualTo(1));
        }

        [Test]
        public async Task LostBeginAndWinRepliesRecoverEvenIfAnotherGrantFollowsTheWin()
        {
            await _client.SyncAsync();
            _loseReply = true;
            Assert.That((await _client.ExecuteAsync(Begin())).Status, Is.EqualTo(EconomyStatus.Pending));
            Assert.That(_device.OfflineAttempt.Id, Is.EqualTo(Guid.Empty));
            Reopen();
            await _client.SyncAsync();
            Assert.That(_device.Confirmed.Attempt.Id, Is.EqualTo(_remote.Confirmed.Attempt.Id));
            Assert.That((await _client.ExecuteAsync(Win())).Status, Is.EqualTo(EconomyStatus.Pending));
            _loseReply = false;
            await SendAsync(EconomyRequest.DailyGift(_rules, _remote.Confirmed));
            var revision = _remote.Confirmed.Revision;
            Reopen();
            await _client.SyncAsync();
            Assert.That(_device.Pending, Is.Empty);
            Assert.That(_device.Confirmed.Revision, Is.EqualTo(revision));
            Assert.That(_device.Load(SaveKeys.Coins), Is.EqualTo(_remote.Load(SaveKeys.Coins)));
        }

        [Test]
        public async Task ConflictingTicketFromAnotherDeviceCannotPayTwiceOrSilentlyDropResult()
        {
            await _client.SyncAsync();
            _disconnected = true;
            await _client.ExecuteAsync(Begin());
            await _client.ExecuteAsync(Win());
            _disconnected = false;
            var pending = _device.Pending[0];
            var other = new EconomyRequest(Guid.NewGuid(), pending.ExpectedRevision, pending.RulesVersion,
                EconomyAction.OfflineWin, pending.AttemptId, pending.CourseId);
            Assert.That((await SendAsync(other)).Status, Is.EqualTo(EconomyStatus.Applied));
            await _client.SyncAsync();
            Assert.That(_client.NeedsReview, Is.True);
            Assert.That(_device.Pending.Count, Is.EqualTo(1));
            Assert.That(_remote.Confirmed.Offline.Used, Is.EqualTo(1));
            _client.DiscardConflict();
            Assert.That(_device.Pending, Is.Empty);
        }
    }
}
