using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Contracts;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models;
using Unity.Services.CloudSave.Models.Data.Player;
using Unity.Services.Core;

[assembly: InternalsVisibleTo("Golfie.EditMode.Tests")]
[assembly: InternalsVisibleTo("Golfie.PlayMode.Tests")]

namespace Golfie.Save
{
    /// <summary>
    /// Reads protected Cloud Save data directly and persists unconfirmed commands before sending them.
    /// </summary>
    public sealed partial class UnitySaveService : ISaveService
    {
        private readonly string _path;
        private readonly Func<string, Task<string>> _integrity;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private PlayerSave _data;
        private SessionInfo _sessionView;
        private bool _online, _disposed, _suspended;
        private Dictionary<string, ProcessedBatch> _batches = new(StringComparer.Ordinal);
        private HashSet<string> _readKeys;
        private int _nextOfflineSlot;
        private long _serverTimeAtAnchor, _serverTimeTimestamp;

        // Cached sessions do not establish an anchor after restart. Offline wall time is only an estimate.
        public long EstimatedServerUnixTime => _serverTimeAtAnchor > 0
            ? _serverTimeAtAnchor + (Stopwatch.GetTimestamp() - _serverTimeTimestamp) / Stopwatch.Frequency
            : DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        public string PlayerId => _data.PlayerId;
        public SessionInfo Session => _sessionView;
        public AttemptData ActiveAttempt => PlayerSave.Copy(_data.LocalAttempt ?? (HasPendingWin ? null : _data.Attempt));
        public bool IsOnline => !_disposed && !_suspended && _online && Authorized;
        public bool IsSyncing => _gate.CurrentCount == 0;
        public bool NeedsReview => !string.IsNullOrEmpty(_data.Conflict);
        public bool HasOfflineAttempt => _data.LocalAttempt != null;
        public int PendingCount => _data.Pending.Count;
        public string SyncMessage => NeedsReview ? _data.Conflict :
            _suspended ? "Switching account." :
            PendingCount > 0 ? $"{PendingCount} result(s) waiting to sync." :
            HasOfflineAttempt ? "Offline round. Rewards are confirmed after syncing." :
            IsOnline ? "" : Session == null ? "Offline. Connect once to enable saved progress." : "Offline";

        public event Action ProgressChanged;
        public event Action StatusChanged;
        public event Action SessionChanged;
        public event Action<GameCommand[], BatchResult> CommandsApplied;

        public UnitySaveService(string directory, string environment, string playerId,
            Func<string, Task<string>> integrity)
        {
            if (string.IsNullOrWhiteSpace(playerId)) throw new ArgumentException(nameof(playerId));
            _integrity = integrity ?? throw new ArgumentNullException(nameof(integrity));
            _path = Path.Combine(directory, "cloudsave-v6",
                RequestFingerprint.AccountId(environment + "/" + playerId) + ".json");
            _data = PlayerSave.Read(_path, environment, playerId);
            _sessionView = PlayerSave.Copy(_data.Session);
            _readKeys = ReadKeys(_data.Session);
            _nextOfflineSlot = NextOfflineSlot(_data);
        }

        public T Load<T>(SaveKey<T> key)
        {
            if (string.IsNullOrEmpty(key.Name)) throw new ArgumentException("A save key needs a name.", nameof(key));
            if (typeof(T) == typeof(int))
                return _data.Values.TryGetValue(key.Name, out int value) ? (T)(object)value : key.DefaultValue;
            if (typeof(T) == typeof(long) && key.Name == SaveKeys.Revision.Name) return (T)(object)_data.Revision;
            if (typeof(T) == typeof(AttemptData) && key.Name == SaveKeys.Attempt.Name) return (T)(object)ActiveAttempt;
            if (typeof(T) == typeof(OfflinePermit) && key.Name == SaveKeys.Offline.Name)
                return (T)(object)PlayerSave.Copy(_data.Offline);
            return key.DefaultValue;
        }

        public async Task OpenSessionAsync()
        {
            await _gate.WaitAsync();
            try
            {
                CheckIdentity();
                var session = await CloudCodeService.Instance.CallModuleEndpointAsync<SessionInfo>(
                    EconomyLimits.ModuleName, "OpenSession");
                CheckIdentity();
                if (session?.Definition == null || session.Definition.Version < 1 || session.ServerUnixTime <= 0 ||
                    string.IsNullOrEmpty(session.ProfileKey) ||
                    session.AccountId != RequestFingerprint.AccountId(session.ProfileKey))
                    throw new InvalidDataException("Cloud Code returned an invalid session.");
                _serverTimeAtAnchor = session.ServerUnixTime;
                _serverTimeTimestamp = Stopwatch.GetTimestamp();
                await RefreshCoreAsync(session);
            }
            catch (Exception error) when (IsServiceFailure(error))
            {
                _online = false;
                throw;
            }
            finally { _gate.Release(); StatusChanged?.Invoke(); }
        }

        public async Task RefreshAsync()
        {
            await _gate.WaitAsync();
            try { await RefreshCoreAsync(); }
            catch (Exception error) when (IsServiceFailure(error)) { _online = false; throw; }
            finally { _gate.Release(); StatusChanged?.Invoke(); }
        }

        private async Task RefreshCoreAsync(SessionInfo session = null)
        {
            CheckIdentity();
            if (session != null) _data.RetainLocalDefinitions(session);
            var sessionKeys = session == null ? _readKeys : ReadKeys(session);
            var keys = _data.InFlight == null ? sessionKeys :
                new HashSet<string>(sessionKeys) { SaveKeys.Batches.Name };
            var items = await ReadSnapshotAsync(keys);
            CheckIdentity();
            T Read<T>(SaveKey<T> key) =>
                items.TryGetValue(key.Name, out Item item) ? item.Value.GetAs<T>() : key.DefaultValue;
            long revision = Read(SaveKeys.Revision);
            if (revision < _data.Revision)
                throw new InvalidDataException("Cloud Save returned an older revision.");

            var next = _data.Clone();
            next.Session = session ?? _data.Session;
            next.Values = new Dictionary<string, int>(items.Count);
            foreach (var pair in items)
            {
                string key = pair.Key;
                if (key == SaveKeys.Revision.Name || key == SaveKeys.Attempt.Name ||
                    key == SaveKeys.Offline.Name || key == SaveKeys.Batches.Name) continue;
                next.Values.Add(key, pair.Value.Value.GetAs<int>());
            }
            next.Revision = revision;
            next.Attempt = Read(SaveKeys.Attempt);
            next.Offline = Read(SaveKeys.Offline);
            var history = Read(SaveKeys.Batches) ?? Array.Empty<ProcessedBatch>();
            var batches = new Dictionary<string, ProcessedBatch>(history.Length, StringComparer.Ordinal);
            foreach (var batch in history) batches.Add(batch.Id, batch);
            Commit(next, sessionKeys);
            _batches = batches;
            _online = true;
            if (session != null) SessionChanged?.Invoke();
            ProgressChanged?.Invoke();
        }

        private async Task<Dictionary<string, Item>> ReadSnapshotAsync(HashSet<string> keys)
        {
            const int pageSize = 20;
            var pages = new List<HashSet<string>>((keys.Count + pageSize - 2) / (pageSize - 1));
            var page = new HashSet<string> { SaveKeys.Revision.Name };
            foreach (string key in keys)
            {
                if (key == SaveKeys.Revision.Name) continue;
                if (page.Count == pageSize)
                {
                    pages.Add(page);
                    page = new HashSet<string> { SaveKeys.Revision.Name };
                }
                page.Add(key);
            }
            pages.Add(page);
            var options = new LoadOptions(new ProtectedReadAccessClassOptions());

            // The SDK paginates at 20 keys. Include the atomic wallet revision in every page.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var snapshot = new Dictionary<string, Item>(keys.Count);
                long? revision = null;
                bool changed = false;
                foreach (var requestedKeys in pages)
                {
                    CheckIdentity();
                    var items = await CloudSaveService.Instance.Data.Player.LoadAsync(requestedKeys, options);
                    CheckIdentity();
                    if (!items.TryGetValue(SaveKeys.Revision.Name, out Item version))
                        throw new InvalidDataException("The Cloud Code account has not been initialized.");
                    long current = version.Value.GetAs<long>();
                    if (revision.HasValue && current != revision.Value)
                    {
                        changed = true;
                        break;
                    }
                    revision = current;
                    foreach (var item in items) snapshot[item.Key] = item.Value;
                }
                if (!changed) return snapshot;
            }
            _online = false;
            throw new InvalidOperationException("Progress changed repeatedly during synchronization. Retry the sync.");
        }

        private static HashSet<string> ReadKeys(SessionInfo session)
        {
            var keys = new HashSet<string>
            {
                SaveKeys.Revision.Name, SaveKeys.Attempt.Name, SaveKeys.Offline.Name,
                SaveKeys.Coins.Name, SaveKeys.Diamonds.Name, SaveKeys.Experience.Name,
                SaveKeys.ClubTier.Name, SaveKeys.Stickers.Name, SaveKeys.GiftDay.Name,
                SaveKeys.DailyRewardLastDay.Name
            };
            if (session == null) return keys;
            AddDefinition(session.Definition);
            foreach (var definition in session.RetainedDefinitions) AddDefinition(definition);
            return keys;

            void AddDefinition(EconomyDefinition definition)
            {
                foreach (var catalog in definition.CourseCatalogs)
                    foreach (var course in catalog.Courses)
                    {
                        keys.Add(SaveKeys.BestStars(course.Id).Name);
                        keys.Add(SaveKeys.FirstWinTime(course.Id).Name);
                    }
                foreach (var catalog in definition.Catalogs)
                    foreach (var item in catalog.Items)
                        foreach (var grant in item.Grants) keys.Add(grant.Key);
                foreach (var ability in definition.Abilities) AddAbility(ability.Id);
            }

            void AddAbility(string id)
            {
                if (string.IsNullOrEmpty(id)) return;
                var uses = SaveKeys.FreeUses(id);
                keys.Add(uses.Used.Name);
                keys.Add(uses.Week.Name);
            }
        }

        private void Commit(PlayerSave next, HashSet<string> sessionKeys = null)
        {
            bool sessionChanged = !ReferenceEquals(next.Session, _data.Session);
            if (sessionChanged) PlayerSave.ValidateDefinitions(next.Session);
            var view = sessionChanged ? PlayerSave.Copy(next.Session) : _sessionView;
            var keys = sessionChanged ? sessionKeys ?? ReadKeys(next.Session) : _readKeys;
            int nextSlot = NextOfflineSlot(next);
            next.Write(_path);
            _data = next;
            _sessionView = view;
            _readKeys = keys;
            _nextOfflineSlot = nextSlot;
        }

        private bool Authorized => UnityServices.State == ServicesInitializationState.Initialized &&
            AuthenticationService.Instance.IsAuthorized &&
            AuthenticationService.Instance.PlayerId == PlayerId;

        private void CheckIdentity()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(UnitySaveService));
            if (_suspended) throw new InvalidOperationException("An account switch is in progress.");
            if (!Authorized) throw new InvalidOperationException("Connect this player's Unity account first.");
        }

        public void SetSuspended(bool suspended)
        {
            _suspended = suspended;
            StatusChanged?.Invoke();
        }

        private static bool IsServiceFailure(Exception error) =>
            error is CloudCodeException or CloudSaveException or RequestFailedException or TimeoutException;

        public void Dispose()
        {
            _disposed = true;
            _online = false;
        }
    }
}
