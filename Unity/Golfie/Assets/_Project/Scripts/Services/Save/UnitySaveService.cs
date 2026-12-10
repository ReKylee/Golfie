using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Golfie.Cloud.Client;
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
    /// <remarks>Call instance operations on Unity's main thread; detached cache work runs on a worker.</remarks>
    public sealed partial class UnitySaveService : ISaveService
    {
        private readonly string _path;
        private readonly Func<string, Task<string>> _integrity;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private PlayerEconomyClient _cloud;
        private PlayerSave _data;
        private SessionInfo _sessionView;
        private bool _online, _disposed, _suspended, _changedWhileSuspended;
        private Dictionary<string, ProcessedBatch> _batches = new(StringComparer.Ordinal);
        private HashSet<string> _readKeys;
        private int _nextOfflineSlot;
        private long _serverTimeAtAnchor, _serverTimeTimestamp;

        // Cached sessions do not establish an anchor after restart. Offline wall time is only an estimate.
        public long EstimatedServerUnixTime => _serverTimeAtAnchor > 0
            ? _serverTimeAtAnchor + (Stopwatch.GetTimestamp() - _serverTimeTimestamp) / Stopwatch.Frequency
            : DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        public string PlayerId => _data.PlayerId;
        private PlayerEconomyClient Cloud => _cloud ??= new PlayerEconomyClient(PlayerId);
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

        public static Task<UnitySaveService> CreateAsync(string directory, string environment, string playerId,
            Func<string, Task<string>> integrity)
        {
            if (string.IsNullOrWhiteSpace(playerId)) throw new ArgumentException(nameof(playerId));
            if (integrity == null) throw new ArgumentNullException(nameof(integrity));
            string path = Path.Combine(directory, "cloudsave-v6",
                RequestFingerprint.AccountId(environment + "/" + playerId) + ".json");
            return Task.Run(() => new UnitySaveService(path, integrity, PlayerSave.Read(path, environment, playerId)));
        }

        private UnitySaveService(string path, Func<string, Task<string>> integrity, PlayerSave data)
        {
            _path = path;
            _integrity = integrity;
            _data = data;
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
                var session = await Cloud.OpenSession();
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
            finally { ReleaseGate(); }
        }

        public async Task RefreshAsync()
        {
            await _gate.WaitAsync();
            try { await RefreshCoreAsync(); }
            catch (Exception error) when (IsServiceFailure(error)) { _online = false; throw; }
            finally { ReleaseGate(); }
        }

        private async Task RefreshCoreAsync(SessionInfo session = null)
        {
            CheckIdentity();
            var sessionKeys = _readKeys;
            if (session != null)
            {
                var current = _data;
                sessionKeys = await Task.Run(() =>
                {
                    current.RetainLocalDefinitions(session);
                    return ReadKeys(session);
                });
                CheckIdentity();
            }
            var keys = _data.InFlight == null ? sessionKeys :
                new HashSet<string>(sessionKeys) { SaveKeys.Batches.Name };
            var items = await ReadSnapshotAsync(keys);
            CheckIdentity();
            T Read<T>(SaveKey<T> key) =>
                items.TryGetValue(key.Name, out Item item) ? item.Value.GetAs<T>() : key.DefaultValue;
            long revision = Read(SaveKeys.Revision);
            if (revision < _data.Revision)
                throw new InvalidDataException("Cloud Save returned an older revision.");

            var values = new Dictionary<string, int>(items.Count);
            foreach (var pair in items)
            {
                string key = pair.Key;
                if (key == SaveKeys.Revision.Name || key == SaveKeys.Attempt.Name ||
                    key == SaveKeys.Offline.Name || key == SaveKeys.Batches.Name) continue;
                values.Add(key, pair.Value.Value.GetAs<int>());
            }
            var attempt = Read(SaveKeys.Attempt);
            var offline = Read(SaveKeys.Offline);
            var history = Read(SaveKeys.Batches) ?? Array.Empty<ProcessedBatch>();
            Dictionary<string, ProcessedBatch> batches = null;
            await CommitAsync(next =>
            {
                next.Session = session ?? next.Session;
                next.Revision = revision;
                batches = new Dictionary<string, ProcessedBatch>(history.Length, StringComparer.Ordinal);
                foreach (var batch in history) batches.Add(batch.Id, batch);
            }, sessionKeys, values, attempt, offline);
            CheckIdentity();
            _batches = batches;
            _online = true;
            if (session != null) SessionChanged?.Invoke();
            if (CanPublish) ProgressChanged?.Invoke();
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

        private async Task CommitAsync(Action<PlayerSave> update, HashSet<string> sessionKeys = null,
            Dictionary<string, int> snapshotValues = null, AttemptData snapshotAttempt = null, OfflinePermit snapshotOffline = null)
        {
            CheckActive();
            var current = _data;
            var currentView = _sessionView;
            var currentKeys = _readKeys;
            // The gate owns the canonical snapshot. Workers only mutate its detached candidate.
            var saved = await Task.Run(() =>
            {
                var next = snapshotValues == null ? current.Clone() : current.Clone(snapshotValues, snapshotAttempt, snapshotOffline);
                update(next);
                bool sessionChanged = !ReferenceEquals(next.Session, current.Session);
                if (sessionChanged) PlayerSave.ValidateDefinitions(next.Session);
                var view = sessionChanged ? PlayerSave.Copy(next.Session) : currentView;
                var keys = sessionChanged ? sessionKeys ?? ReadKeys(next.Session) : currentKeys;
                int nextSlot = NextOfflineSlot(next);
                next.Write(_path);
                return (Data: next, View: view, Keys: keys, NextSlot: nextSlot);
            });
            if (_disposed) throw new ObjectDisposedException(nameof(UnitySaveService));
            _data = saved.Data;
            _sessionView = saved.View;
            _readKeys = saved.Keys;
            _nextOfflineSlot = saved.NextSlot;
            if (_suspended)
            {
                _changedWhileSuspended = true;
                throw new InvalidOperationException("An account switch is in progress.");
            }
        }

        private bool Authorized => UnityServices.State == ServicesInitializationState.Initialized &&
            AuthenticationService.Instance.IsAuthorized &&
            AuthenticationService.Instance.PlayerId == PlayerId;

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

        private bool CanPublish => !_disposed && !_suspended;

        private void ReleaseGate()
        {
            _gate.Release();
            if (CanPublish) StatusChanged?.Invoke();
        }

        public void SetSuspended(bool suspended)
        {
            if (_disposed) return;
            _suspended = suspended;
            if (suspended)
            {
                StatusChanged?.Invoke();
                return;
            }
            if (_changedWhileSuspended)
            {
                _changedWhileSuspended = false;
                SessionChanged?.Invoke();
                if (CanPublish) ProgressChanged?.Invoke();
            }
            if (CanPublish) StatusChanged?.Invoke();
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
