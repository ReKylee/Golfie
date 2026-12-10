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
        private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);
        private readonly Dictionary<string, object> _changes = new(StringComparer.Ordinal);
        private readonly HashSet<string> _readKeys = new(StringComparer.Ordinal);
        private Dictionary<string, ProcessedBatch> _batchesById;
        internal IReadOnlyDictionary<string, object> Changes => _changes;
        internal string RevisionLock { get; private set; }

        internal PlayerData(IReadOnlyDictionary<string, object> values = null)
        {
            if (values != null)
                foreach (var pair in values) _values.Add(pair.Key, pair.Value);
        }

        public T Load<T>(SaveKey<T> key)
        {
            if (!_values.TryGetValue(key.Name, out var value)) return key.DefaultValue;
            if (value is T cached) return cached;
            T decoded = Decode<T>(value);
            _values[key.Name] = decoded;
            return decoded;
        }

        internal ProcessedBatch FindBatch(string id)
        {
            _batchesById ??= Load(SaveKeys.Batches).ToDictionary(batch => batch.Id, StringComparer.Ordinal);
            return _batchesById.GetValueOrDefault(id);
        }

        internal Dictionary<string, T> LoadMap<T>(SaveKey<Dictionary<string, T>> key)
        {
            var values = Load(key);
            if (values != null) return values;
            values = new Dictionary<string, T>(StringComparer.Ordinal);
            _values[key.Name] = values;
            return values;
        }

        internal int Amount(string key)
        {
            if (!_values.TryGetValue(key, out var value)) return 0;
            if (value is int cached) return cached;
            int amount = Decode<int>(value);
            _values[key] = amount;
            return amount;
        }

        internal void Set<T>(SaveKey<T> key, T value) => Set(key.Name, value);

        internal void Set(string key, object value)
        {
            _values[key] = value;
            _changes[key] = value;
            if (key == SaveKeys.Batches.Name) _batchesById = null;
        }

        internal Dictionary<string, int> IntegerChanges() =>
            _changes.Where(pair => pair.Value is int).ToDictionary(pair => pair.Key, pair => (int)pair.Value);

        internal static async Task<PlayerData> ReadAsync(IGameApiClient api, IExecutionContext context,
            string playerId, IEnumerable<string> keys)
        {
            var data = new PlayerData();
            await data.ReadMissingAsync(api, context, playerId, keys);
            return data;
        }

        internal async Task ReadMissingAsync(IGameApiClient api, IExecutionContext context,
            string playerId, IEnumerable<string> keys)
        {
            // Keep the first revision lock across every read, including keys that were absent.
            var requested = keys.Prepend(SaveKeys.Revision.Name).Where(key => !_readKeys.Contains(key))
                .Distinct(StringComparer.Ordinal).ToList();
            for (int offset = 0; offset < requested.Count; offset += EconomyLimits.AtomicKeys)
            {
                var chunk = requested.GetRange(offset, Math.Min(EconomyLimits.AtomicKeys, requested.Count - offset));
                var allowed = new HashSet<string>(chunk, StringComparer.Ordinal);
                var response = await api.CloudSaveData.GetProtectedItemsAsync(context, context.ServiceToken,
                    context.ProjectId, playerId, chunk);
                foreach (var item in response.Data.Results)
                {
                    if (!allowed.Contains(item.Key) || !_values.TryAdd(item.Key, item.Value))
                        throw new InvalidDataException("Cloud Save returned unexpected protected data.");
                    if (item.Key == SaveKeys.Revision.Name)
                        RevisionLock = item.WriteLock;
                }
                _readKeys.UnionWith(chunk);
            }
        }

        internal async Task<bool> CommitAsync(IGameApiClient api, IExecutionContext context, string playerId)
        {
            if (RevisionLock == null || !_changes.ContainsKey(SaveKeys.Revision.Name))
                throw new InvalidOperationException("Every mutation requires the loaded revision lock.");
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
