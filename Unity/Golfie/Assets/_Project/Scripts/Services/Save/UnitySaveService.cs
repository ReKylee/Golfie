using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Cloud.Client;
using Golfie.Contracts;
using Golfie.Services;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.Core;

namespace Golfie.Save
{
    /// <summary>
    /// Owns one player's confirmed checkpoint. Worker threads stage files and snapshots.
    /// Unity's main thread adopts a completed checkpoint before notifying any subscribers.
    /// </summary>
    internal sealed partial class UnitySaveService : IPlayerSave
    {
        private enum Connection { Offline, Connecting, Online }

        private readonly SemaphoreSlim _gate = new(1, 1);
        private PlayerSave _data = new();
        private EconomyInstallation _installation;
        private readonly IContentInstaller _content;
        private readonly IIntegrityService _integrity;
        private readonly string _directory, _environment, _projectId;
        private readonly EconomyDefinition _bundled;
        private readonly ProgressNotifications _notifications;
        private PlayerEconomyClient _client;
        private CommandResult _gift;
        private Connection _connection;
        private bool _disposed, _suspended;
        private long _serverTime, _receivedAt;

        private PlayerEconomyClient Cloud => _client ??= new PlayerEconomyClient(PlayerId);
        public string PlayerId { get; private set; }
        public SessionInfo Session { get; private set; }
        public bool IsOnline => _connection == Connection.Online && !_disposed && !_suspended && Authorized;
        bool IPlayerSave.NeedsNotificationConnection => _notifications.NeedsConnection;
        public bool IsSyncing => _gate.CurrentCount == 0;
        public bool NeedsReview => CanDiscardPending || PendingCount == 0 && _data.IneligibleWins > 0;
        public bool CanDiscardPending => _data.UnavailableOfflineRound || _data.Conflict != null && _data.InFlight != null;
        public bool HasOfflineAttempt => _data.LocalAttempt != null;
        public int PendingCount => _data.Pending.Count;
        public AttemptData ActiveAttempt => Session == null ? null :
            PlayerSave.Copy(_data.LocalAttempt != null && !_data.UnavailableOfflineRound
                ? _data.LocalAttempt : HasPendingWin ? null : _data.Attempt);

        // A cached anchor never survives a process restart. Device time is only a presentation estimate.
        public long EstimatedServerUnixTime => _serverTime == 0 ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() :
            _serverTime + (Stopwatch.GetTimestamp() - _receivedAt) / Stopwatch.Frequency;

        public string SyncMessage
        {
            get
            {
                if (_suspended) return "Switching account.";
                if (_data.UnavailableOfflineRound) return "The course version for your unfinished offline round is unavailable.";
                if (_data.Conflict != null) return _data.Conflict;
                if (PendingCount > 0) return $"{PendingCount} waiting to sync.";
                if (_data.IneligibleWins == 1) return "One offline result was ineligible. Confirmed rewards are saved.";
                if (_data.IneligibleWins > 1) return $"{_data.IneligibleWins} offline results were ineligible. Confirmed rewards are saved.";
                if (HasOfflineAttempt) return "Offline round. Rewards are confirmed after syncing.";
                if (_connection == Connection.Connecting) return string.Empty;
                if (Session == null) return "Practice only. Connect to save progress and earn rewards.";
                return IsOnline ? string.Empty : "Offline";
            }
        }

        public event Action ProgressChanged;
        public event Action StatusChanged;
        public event Action SessionChanged;
        public event Action<GameCommand[], BatchResult> CommandsApplied;
        public event Action<OfflinePermit> OfflineClaimsBlocked;
        public event Action<AttemptData, CommandKind> OfflineRoundChanged;
        public event Action<CommandResult> GiftConfirmed;
        public event Action<AdPlacement, AdReceipt> AdRewardConfirmed;
        public event Action<SessionInfo> AssignmentConfirmed;

        public event Action RefreshRequested;

        internal UnitySaveService(string directory, string environment, string projectId, EconomyDefinition bundled,
            IIntegrityService integrity, IContentInstaller content)
        {
            _directory = directory;
            _environment = environment;
            _projectId = projectId;
            _bundled = bundled;
            _integrity = integrity;
            _content = content;
            _notifications = new ProgressNotifications(environment, () => RefreshRequested?.Invoke());
        }

        // First sign-in keeps the same map subscriptions. Switching to a different player creates a new save.
        public async Task AttachPlayerAsync(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId)) throw new ArgumentException("A player identity is required.", nameof(playerId));
            await _gate.WaitAsync();
            try
            {
                CheckActive();
                if (PlayerId != null) throw new InvalidOperationException("This save already belongs to a player.");
                var (installation, checkpoint) = await Task.Run(() =>
                {
                    var storage = new EconomyInstallation(_directory, _projectId, _environment, playerId, _bundled);
                    return (storage, storage.Restore());
                });

                CheckActive();
                if (checkpoint.Session?.Definition != null)
                {
                    try { await _content.PrepareAsync(checkpoint.Session.Definition, checkpoint.Values, allowDownload: false); }
                    catch (InvalidOperationException)
                    {
                        // An uninstalled content bundle cannot be shown until the next successful sync.
                        checkpoint.Session.Definition = null;
                    }
                    CheckActive();
                    if (checkpoint.Session.Definition != null) Session = PlayerSave.View(checkpoint.Session);
                }
                PlayerId = playerId;
                _installation = installation;
                _data = checkpoint;
                if (Session == null) return;
                SessionChanged?.Invoke();
                ProgressChanged?.Invoke();
            }
            finally { ReleaseGate(); }
        }

        public int Load(SaveKey<int> key) => Session != null && _data.Values.TryGetValue(key.Name, out int value)
            ? value : key.DefaultValue;

        public CommandResult TakeGift()
        {
            var gift = _gift;
            _gift = null;
            return gift;
        }

        // Unlinked guests cannot return to recover an outstanding payment after switching.
        bool IPlayerSave.CanDetach(bool linked) => PendingCount == 0 && !HasOfflineAttempt &&
            _data.Attempt == null && (linked || _data.Checkouts == null);

        public void BeginConnection()
        {
            // Keep confirmed balances and actionable notices while the initial request is pending.
            if (_connection != Connection.Offline) return;
            _connection = Connection.Connecting;
            StatusChanged?.Invoke();
        }

        public async Task OpenSessionAsync()
        {
            await _gate.WaitAsync();
            var previous = Session;
            try
            {
                if (RefreshRequested != null) _notifications.Connect();
                ExecuteBatchRequest claims = null;
                if (PendingCount > 0 && !NeedsReview && _data.Pending[0].Kind == CommandKind.OfflineWin)
                {
                    if (_data.InFlight == null) await CommitAsync(next => claims = next.PrepareBatch());
                    else claims = _data.Request();
                }
                await RefreshCoreAsync(claims: claims);
            }
            // Once the new session is installed, an error from a subscriber is not a disconnect.
            catch when (ReferenceEquals(Session, previous))
            {
                _connection = Connection.Offline;
                throw;
            }
            finally { ReleaseGate(); }
        }

        private async Task<BatchResult> RefreshCoreAsync(bool allowRebase = true, ExecuteBatchRequest claims = null)
        {
            CheckIdentity();
            // Never let a player-controlled disk revision suppress the first authoritative snapshot.
            long known = _serverTime == 0 ? -1 : _data.Revision;
            var pending = _data.InFlight;
            var request = new SessionRequest
            {
                KnownRevision = known, InstalledKeys = _installation.InstalledKeys,
                ReceiptId = claims == null ? pending?.Id : null,
                AdTickets = _data.AdTickets,
                OfflineClaims = claims,
                HasMorePending = HasOfflineAttempt || PendingCount > (pending?.Count ?? 0)
            };
            if (_installation.RequiresIntegrity)
            {
                string identity = claims == null ? request.ReceiptId : pending.Fingerprint;
                request.IntegrityToken = await _integrity.RequestAsync(RequestFingerprint.Session(_installation.Profile,
                    known, identity, request.HasMorePending));
                CheckIdentity();
            }
            var opened = await Cloud.OpenSession(request);
            long receivedAt = Stopwatch.GetTimestamp();
            CheckIdentity();
            if (opened == null || opened.ServerUnixTime <= 0 || opened.RevisionAtOpen < 0 || opened.RevisionAtOpen < known ||
                opened.Progress == null && known != opened.RevisionAtOpen)
                throw new InvalidDataException("The session is missing confirmed progress.");

            var current = _data;
            var staged = await Task.Run(() => _installation.Resolve(opened, current));
            CheckIdentity();
            bool newDefinition = !ReferenceEquals(Session?.Definition, opened.Definition);
            bool snapshot = opened.Progress != null;
            if (newDefinition || snapshot)
            {
                await _content.PrepareAsync(opened.Definition, opened.Progress ?? current.Values, allowDownload: true);
                CheckIdentity();
            }

            bool changed = newDefinition || !Session.RetainedSelections.AsSpan().SequenceEqual(opened.RetainedSelections);
            bool availability = changed || Session.AssignmentEndsAt != opened.AssignmentEndsAt ||
                !SameDeadlines(Session.Deadlines, opened.Deadlines);
            var confirmation = opened.ConfirmedBatch;
            if (confirmation != null && (pending == null || confirmation.Id != pending.Id ||
                confirmation.Hash != pending.Fingerprint || confirmation.Result == null))
                throw new InvalidDataException("The saved receipt belongs to another request.");
            var gift = opened.Gift;
            var adReceipts = opened.AdReceipts;
            bool blocked = opened.ClaimRejected;
            if (snapshot || availability || confirmation != null || adReceipts != null || blocked ||
                Session.RequiresIntegrity != opened.RequiresIntegrity)
            {
                // The recovered receipt and newer balances share a single atomic pointer change.
                await CommitAsync(next => next.AcceptSession(opened, allowRebase), staged, changed);
                CheckIdentity();
            }

            Session = PlayerSave.View(opened);
            _serverTime = opened.ServerUnixTime;
            _receivedAt = receivedAt;
            _gift = gift ?? _gift;
            _connection = Connection.Online;
            if (availability) SessionChanged?.Invoke();
            AssignmentConfirmed?.Invoke(Session);
            if (blocked) OfflineClaimsBlocked?.Invoke(current.Offline);
            if (gift != null) GiftConfirmed?.Invoke(gift);
            if (adReceipts != null)
                foreach (var receipt in adReceipts)
                    if (receipt.Value.Revision > 0)
                        AdRewardConfirmed?.Invoke(receipt.Key, receipt.Value);
            if (snapshot || confirmation != null) ProgressChanged?.Invoke();
            if (confirmation != null) CommandsApplied?.Invoke((claims ?? current.Request()).Commands, confirmation.Result);
            return confirmation?.Result;
        }

        private static bool SameDeadlines(Dictionary<string, long> before, Dictionary<string, long> after)
        {
            if ((before?.Count ?? 0) != (after?.Count ?? 0)) return false;
            if (before == null || before.Count == 0) return true;
            foreach (var entry in before)
                if (!after.TryGetValue(entry.Key, out long deadline) || deadline != entry.Value) return false;
            return true;
        }

        private async Task CommitAsync(Action<PlayerSave> update, Dictionary<string, object> staged = null, bool prune = false)
        {
            CheckActive();
            var current = _data;
            var candidate = await Task.Run(() =>
            {
                var next = current.Candidate();
                update(next);
                bool retired = current.Pending.Count > next.Pending.Count &&
                    current.Pending[0].RulesVersion != next.Session.Selection;
                _installation.Commit(next, staged, prune || retired);
                return next;
            });
            CheckActive();
            _data = candidate;
        }

        private bool Authorized => PlayerId != null && UnityServices.State == ServicesInitializationState.Initialized &&
            AuthenticationService.Instance.IsAuthorized && AuthenticationService.Instance.PlayerId == PlayerId;

        private void CheckIdentity()
        {
            CheckActive();
            if (!Authorized) throw new InvalidOperationException("Connect this player's Unity account first.");
        }

        private void CheckActive()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(UnitySaveService));
            if (_suspended) throw new InvalidOperationException("An account switch is in progress.");
        }

        private void ReleaseGate()
        {
            _gate.Release();
            if (!_disposed && !_suspended) StatusChanged?.Invoke();
        }

        public void Disconnect()
        {
            _notifications.Disconnect();
            if (_connection == Connection.Offline) return;
            _connection = Connection.Offline;
            if (!_disposed && !_suspended) StatusChanged?.Invoke();
        }

        public void SetSuspended(bool suspended)
        {
            if (_disposed || suspended == _suspended) return;
            if (IsSyncing) throw new InvalidOperationException("Finish syncing before switching accounts.");
            _suspended = suspended;
            StatusChanged?.Invoke();
        }

        private static bool IsServiceFailure(Exception error) =>
            error is CloudCodeException or RequestFailedException or TimeoutException;

        public void Dispose()
        {
            _disposed = true;
            _notifications.Disconnect();
            RefreshRequested = null;
            _connection = Connection.Offline;
            // An in-progress atomic write may finish. It must never publish into the replacement account.
            SessionChanged = null;
            ProgressChanged = null;
            StatusChanged = null;
            CommandsApplied = null;
            AssignmentConfirmed = null;
            OfflineRoundChanged = null;
            OfflineClaimsBlocked = null;
            GiftConfirmed = null;
            AdRewardConfirmed = null;
        }
    }
}
