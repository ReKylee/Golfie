using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.CloudSave.Model;

namespace Golfie.Cloud
{
    /// <summary>
    /// One invocation's protected keys and staged writes. The revision lock guards the entire batch.
    /// </summary>
    internal sealed partial class PlayerData
    {
        private readonly Dictionary<string, object> _values;
        private readonly Dictionary<string, object> _changes = new(StringComparer.Ordinal);
        private Dictionary<string, int> _progress;
        private Dictionary<string, int> _delta;

        internal IReadOnlyDictionary<string, object> Changes => _changes;
        internal string RevisionLock { get; private set; }
        internal Dictionary<string, int> Progress => _progress ??= LoadMap(SaveKeys.Progress);

        internal PlayerData(Dictionary<string, object> values) => _values = values;

        internal T LoadRecord<T>(SaveKey<T> key)
        {
            if (!_values.TryGetValue(key.Name, out var value)) return key.DefaultValue;
            if (value == null) return default;
            if (value is T cached) return cached;
            T decoded = Decode<T>(value);
            _values[key.Name] = decoded;
            return decoded;
        }

        internal ProcessedBatch FindBatch(string id)
        {
            // One lookup per invocation. A retry is usually the most recent of at most 32 batches.
            var batches = LoadRecord(SaveKeys.Batches);
            for (int i = batches.Length - 1; i >= 0; i--)
                if (batches[i].Id == id) return batches[i];
            return null;
        }

        internal Dictionary<string, T> LoadMap<T>(SaveKey<Dictionary<string, T>> key)
        {
            var values = LoadRecord(key);
            if (values != null) return values;
            values = new Dictionary<string, T>(StringComparer.Ordinal);
            _values[key.Name] = values;
            return values;
        }

        internal int Load(SaveKey<int> key) => LeaderboardIds.Contains(key.Name)
            ? LoadRecord(key) : Progress.GetValueOrDefault(key.Name, key.DefaultValue);
        internal bool Spend(SaveKey<int> key, int amount)
        {
            int balance = Load(key);
            if (amount < 0 || amount > balance) return false;
            if (amount > 0) Set(key, balance - amount);
            return true;
        }

        internal void Credit(SaveKey<int> key, int amount)
        {
            if (amount < 0) throw new InvalidDataException("A grant cannot debit an account.");
            if (amount > 0) Set(key, checked(Load(key) + amount));
        }

        internal int Amount(string key) => Progress.GetValueOrDefault(key);
        internal void Set(SaveKey<int> key, int value)
        {
            if (!LeaderboardIds.Contains(key.Name))
            {
                Set(key.Name, value);
                return;
            }
            // The native key-saved event carries this scalar without a second read.
            SetRecord(key, value);
            IntegerChanges()[key.Name] = value;
        }

        internal void Set(string key, int value)
        {
            Progress[key] = value;
            _changes[SaveKeys.Progress.Name] = Progress;
            IntegerChanges()[key] = value;
        }

        internal void SetRecord<T>(SaveKey<T> key, T value)
        {
            _values[key.Name] = value;
            _changes[key.Name] = value;
        }

        internal Dictionary<string, int> IntegerChanges() => _delta ??= new Dictionary<string, int>(StringComparer.Ordinal);

        internal static async Task<PlayerData> ReadAsync(IGameApiClient api, IExecutionContext context,
            string playerId, IEnumerable<string> keys)
        {
            var requested = new List<string> { SaveKeys.Revision.Name };
            requested.AddRange(keys);
            var response = await api.CloudSaveData.GetProtectedItemsAsync(context, context.ServiceToken,
                context.ProjectId, playerId, requested);
            var values = new Dictionary<string, object>(response.Data.Results.Count, StringComparer.Ordinal);
            string revisionLock = null;
            foreach (var item in response.Data.Results)
            {
                values.Add(item.Key, item.Value);
                if (item.Key == SaveKeys.Revision.Name) revisionLock = item.WriteLock;
            }
            if (revisionLock == null && values.Count != 0)
                throw new InvalidDataException("Protected state exists without a revision lock.");
            return new PlayerData(values) { RevisionLock = revisionLock };
        }

        // Push is only an invalidation hint. A disconnected device reads the revision on its next session.
        internal static async Task PushChangesAsync(IPushClient push, IExecutionContext context, string playerId)
        {
            try { await push.SendPlayerMessageAsync(context, "{}", SaveKeys.ProgressChanged, playerId); }
            catch (Exception) { /* The protected write has already committed. */ }
        }

        internal async Task<bool> CommitAsync(IGameApiClient api, IExecutionContext context, string playerId)
        {
            if (!_changes.ContainsKey(SaveKeys.Revision.Name) || RevisionLock == null && !_changes.ContainsKey(SaveKeys.AccountId.Name))
                throw new InvalidOperationException("Only the initial player session can create a protected revision.");
            if (_changes.Count > EconomyLimits.AtomicKeys)
                throw new InvalidOperationException("The transaction exceeds the atomic Cloud Save batch limit.");
            var body = new SetItemBatchBody(_changes.Select(pair => new SetItemBody(pair.Key, Encode(pair.Value),
                pair.Key == SaveKeys.Revision.Name ? RevisionLock : null)).ToList());
            try
            {
                await api.CloudSaveData.SetProtectedItemBatchAsync(context, context.ServiceToken,
                    context.ProjectId, playerId, body);
                RevisionLock = null;
                return true;
            }
            catch (ApiException error) when (error.Response.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                return false;
            }
            catch (ApiException error) when (error.Response.StatusCode is
                System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.RequestEntityTooLarge)
            {
                throw new InvalidOperationException(
                    "Cloud Save rejected the protected transaction. Check its validation error and the player's " +
                    "5 MiB / 2,000-key protected-data limits. Keep pending store orders unconfirmed and preserve " +
                    "purchase hashes; resolve the storage or validation failure before retrying the same operation.", error);
            }
        }
    }
}
