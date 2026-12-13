using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Cloud.Client;
using Golfie.Contracts;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.Core;

namespace Golfie.Save
{
    /// <summary>
    /// Owns one player's confirmed checkpoint. Worker threads stage files and snapshots.
    /// Unity's main thread adopts a completed checkpoint before notifying any subscribers.
    /// </summary>
    public sealed partial class UnitySaveService : IPurchaseSave, IAdSave
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private PlayerSave _data = new();
        private EconomyInstallation _installation;
        private Func<EconomyDefinition, Task> _prepareContent;
        private Func<string, Task<string>> _integrity;
        private PlayerEconomyClient _client;
        private CommandResult _gift;
        private bool _online, _disposed, _suspended;
        private long _serverTime, _receivedAt;

        private PlayerEconomyClient Cloud => _client ??= new PlayerEconomyClient(PlayerId);
        public string PlayerId { get; private set; }
        public SessionInfo Session { get; private set; }
        public bool IsOnline => _online && !_disposed && !_suspended && Authorized;
        public bool IsSyncing => _gate.CurrentCount == 0;
        public bool NeedsReview => CanDiscardPending || PendingCount == 0 && _data.IneligibleWins > 0;
        public bool CanDiscardPending => _data.Conflict != null && _data.InFlight != null;
        public bool HasOfflineAttempt => _data.LocalAttempt != null;
        public int PendingCount => _data.Pending.Count;
        public AttemptData ActiveAttempt => Session == null ? null :
            PlayerSave.Copy(_data.LocalAttempt ?? (HasPendingWin ? null : _data.Attempt));

        // A cached anchor never survives a process restart. Device time is only a presentation estimate.
        public long EstimatedServerUnixTime => _serverTime == 0 ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() :
            _serverTime + (Stopwatch.GetTimestamp() - _receivedAt) / Stopwatch.Frequency;

        public string SyncMessage
        {
            get
            {
                if (_suspended) return "Switching account.";
                if (_data.Conflict != null) return _data.Conflict;
                if (PendingCount > 0) return $"{PendingCount} waiting to sync.";
                if (_data.IneligibleWins == 1) return "One offline result was ineligible. Confirmed rewards are saved.";
                if (_data.IneligibleWins > 1) return $"{_data.IneligibleWins} offline results were ineligible. Confirmed rewards are saved.";
                if (HasOfflineAttempt) return "Offline round. Rewards are confirmed after syncing.";
                if (Session == null) return "Practice only. Connect to save progress and earn rewards.";
                return IsOnline ? string.Empty : "Offline";
            }
        }

        public event Action ProgressChanged;
        public event Action StatusChanged;
        public event Action SessionChanged;
        public event Action<GameCommand[], BatchResult> CommandsApplied;
        internal event Action<CommandResult> GiftConfirmed;
        internal event Action<SessionInfo> AssignmentConfirmed;

        private UnitySaveService() { }

        public static UnitySaveService CreatePractice() => new();

        public static async Task<UnitySaveService> CreateAsync(string directory, string environment, string playerId,
            Func<string, Task<string>> integrity, string projectId, EconomyDefinition bundled,
            Func<EconomyDefinition, Task> prepareContent)
        {
            var save = CreatePractice();
            await save.AttachPlayerAsync(directory, environment, playerId, integrity, projectId, bundled, prepareContent);
            return save;
        }

        // First sign-in keeps the same map subscriptions. Switching to a different player creates a new save.
        internal async Task AttachPlayerAsync(string directory, string environment, string playerId,
            Func<string, Task<string>> integrity, string projectId, EconomyDefinition bundled,
            Func<EconomyDefinition, Task> prepareContent)
        {
            if (string.IsNullOrWhiteSpace(projectId) || string.IsNullOrWhiteSpace(environment) ||
                string.IsNullOrWhiteSpace(playerId)) throw new ArgumentException("A complete player identity is required.");
            await _gate.WaitAsync();
            try
            {
                CheckActive();
                if (PlayerId != null) throw new InvalidOperationException("This save already belongs to a player.");
                var (installation, checkpoint) = await Task.Run(() =>
                {
                    var storage = new EconomyInstallation(directory, projectId, environment, playerId, bundled);
                    return (storage, storage.Restore());
                });

                CheckActive();
                if (checkpoint.Session?.Definition != null)
                {
                    try { await prepareContent(checkpoint.Session.Definition); }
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
                _integrity = integrity;
                _prepareContent = prepareContent;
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

        public async Task OpenSessionAsync()
        {
            await _gate.WaitAsync();
            try
            {
                ExecuteBatchRequest claims = null;
                if (PendingCount > 0 && !NeedsReview && _data.Pending[0].Kind == CommandKind.OfflineWin)
                {
                    if (_data.InFlight == null) await CommitAsync(next => claims = next.PrepareBatch());
                    else claims = _data.Request();
                }
                await RefreshCoreAsync(claims: claims);
            }
            catch { _online = false; throw; }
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
                OfflineClaims = claims,
                HasMorePending = HasOfflineAttempt || PendingCount > (pending?.Count ?? 0)
            };
            if (_installation.RequiresIntegrity)
            {
                string identity = claims == null ? request.ReceiptId : pending.Fingerprint;
                request.IntegrityToken = await _integrity(RequestFingerprint.Session(_installation.Profile,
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
            if (newDefinition)
            {
                await _prepareContent(opened.Definition);
                CheckIdentity();
            }

            bool changed = newDefinition || !Session.RetainedSelections.AsSpan().SequenceEqual(opened.RetainedSelections);
            bool availability = changed || Session.AssignmentEndsAt != opened.AssignmentEndsAt ||
                !SameDeadlines(Session.Deadlines, opened.Deadlines);
            bool snapshot = opened.Progress != null;
            var confirmation = opened.ConfirmedBatch;
            if (confirmation != null && (pending == null || confirmation.Id != pending.Id ||
                confirmation.Hash != pending.Fingerprint || confirmation.Result == null))
                throw new InvalidDataException("The saved receipt belongs to another request.");
            var gift = opened.Gift;
            if (snapshot || availability || confirmation != null || opened.ClaimRejected || Session.RequiresIntegrity != opened.RequiresIntegrity)
            {
                // The recovered receipt and newer balances share a single atomic pointer change.
                await CommitAsync(next => next.AcceptSession(opened, allowRebase), staged, changed);
                CheckIdentity();
            }

            bool attribution = _serverTime == 0 || availability || Session.AssignmentId != opened.AssignmentId ||
                Session.ConfigAssignmentHash != opened.ConfigAssignmentHash;
            Session = PlayerSave.View(opened);
            _serverTime = opened.ServerUnixTime;
            _receivedAt = receivedAt;
            _gift = gift ?? _gift;
            _online = true;
            if (availability) SessionChanged?.Invoke();
            if (attribution) AssignmentConfirmed?.Invoke(Session);
            if (gift != null) GiftConfirmed?.Invoke(gift);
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

        internal void Disconnect()
        {
            if (!_online) return;
            _online = false;
            if (!_disposed && !_suspended) StatusChanged?.Invoke();
        }

        internal void SetSuspended(bool suspended)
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
            _online = false;
            // An in-progress atomic write may finish. It must never publish into the replacement account.
            SessionChanged = null;
            ProgressChanged = null;
            StatusChanged = null;
            CommandsApplied = null;
            AssignmentConfirmed = null;
            GiftConfirmed = null;
        }
    }
}
