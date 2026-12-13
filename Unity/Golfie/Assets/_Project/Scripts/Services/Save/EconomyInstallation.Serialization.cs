using System;
using System.Collections.Generic;
using System.IO;
using Golfie.Contracts;
using Newtonsoft.Json;

namespace Golfie.Save
{
    /// <summary>
    /// Immutable resources are shared within one project and environment. Only the account checkpoint
    /// selects resources. A file left by an interrupted installation cannot activate another assignment.
    /// </summary>
    internal sealed class EconomyInstallation
    {
        private readonly EconomyDefinition _bundled;
        private readonly string _directory;
        private readonly string _accountId;
        private readonly string _path;
        private readonly Dictionary<string, object> _installed = new(StringComparer.Ordinal);
        private string[] _keys;
        private bool _bundleReplacesFiles;

        internal string Profile { get; }
        internal bool RequiresIntegrity { get; }

        internal EconomyInstallation(string directory, string project, string environment,
            string playerId, EconomyDefinition bundled)
        {
            string scope = project + "/" + environment;
            Profile = scope + "/" + playerId;
            _accountId = RequestFingerprint.AccountId(Profile);
            RequiresIntegrity = RequestFingerprint.RequiresIntegrity(environment);
            _directory = Path.Combine(directory, "Golfie", RequestFingerprint.AccountId(scope));
            _path = Path.Combine(_directory, "player_" + _accountId + ".json");
            _bundled = bundled;
            foreach (var resource in EconomyResources.Enumerate(bundled))
                _installed.Add(resource.Key, resource.Value);
            if (!Directory.Exists(_directory)) return;

            // A null entry is a disk resource that has not been needed in memory yet.
            foreach (string file in Directory.EnumerateFiles(_directory, "golfie_*.json"))
                if (!_installed.TryAdd(Path.GetFileNameWithoutExtension(file), null)) _bundleReplacesFiles = true;
        }

        internal string[] InstalledKeys
        {
            get
            {
                if (_keys != null) return _keys;
                _keys = new string[_installed.Count];
                _installed.Keys.CopyTo(_keys, 0);
                return _keys;
            }
        }

        internal PlayerSave Restore()
        {
            var player = PlayerSave.Read(_path, Profile, _accountId);
            if (player.Session != null)
            {
                try { Resolve(player.Session, null); }
                catch (Exception error) when (error is IOException or JsonException or InvalidDataException or ArgumentException)
                {
                    // A retired bundle may no longer contain the assigned version. Keep pending evidence
                    // and withhold the incomplete assignment until the next authoritative response.
                    player.Session.Definition = null;
                }
            }
            if (_bundleReplacesFiles) Prune(player);
            return player;
        }

        // Called on the save worker. Stage only new resources until presentation is ready on the main thread.
        internal Dictionary<string, object> Resolve(SessionInfo incoming, PlayerSave previous)
        {
            if (incoming.ProfileKey != Profile || incoming.AccountId != _accountId ||
                incoming.RetainedSelections == null)
                throw new InvalidDataException("This session does not belong to the active player.");

            Dictionary<string, object> staged = null;
            var prior = previous?.Session;
            var current = Select(incoming.Selection, prior?.Definition ?? _bundled);
            int count = incoming.RetainedSelections.Length;
            var retained = count == 0 ? Array.Empty<EconomyDefinition>() : new EconomyDefinition[count];
            for (int i = 0; i < count; i++) retained[i] = Select(incoming.RetainedSelections[i], current);

            // A device can be mid-round when a different permit is issued on another device.
            string playing = prior?.Definition != null ? previous.LocalAttempt?.RulesVersion : null;
            if (playing != null && playing != current.Version && Array.IndexOf(incoming.RetainedSelections, playing) < 0)
            {
                Array.Resize(ref retained, retained.Length + 1);
                retained[retained.Length - 1] = Select(playing, current);
                incoming.RetainedSelections = Array.ConvertAll(retained, definition => definition.Version);
            }
            incoming.Definition = current;
            incoming.RetainedDefinitions = retained;
            return staged;

            EconomyDefinition Select(string selection, EconomyDefinition basis)
            {
                if (basis.Version == selection) return basis;
                if (_bundled.Version == selection) return _bundled;
                if (prior?.Definition?.Version == selection && selection != null) return prior.Definition;
                if (prior != null)
                    foreach (var saved in prior.RetainedDefinitions)
                        if (saved.Version == selection) return saved;
                return EconomyResources.Resolve(selection, Read, basis);
            }

            object Read(string key, Type type)
            {
                if (_installed.TryGetValue(key, out object value))
                {
                    if (value != null) return value;
                    try { return _installed[key] = Decode(PlayerSave.ReadFile(ResourceFile(key)), type); }
                    catch
                    {
                        // The next session must ask the server for this resource.
                        _installed.Remove(key);
                        _keys = null;
                        throw;
                    }
                }
                if (staged != null && staged.TryGetValue(key, out value)) return value;
                if (incoming.Resources == null || !incoming.Resources.TryGetValue(key, out string json))
                    throw new InvalidDataException("The session is missing " + key);
                staged ??= new Dictionary<string, object>(StringComparer.Ordinal);
                return staged[key] = Decode(json, type);
            }
        }

        private static object Decode(string json, Type type) =>
            JsonConvert.DeserializeObject(json, type, PlayerSave.JsonSettings) ??
                throw new InvalidDataException("An economy resource is empty.");

        private string ResourceFile(string key) => Path.Combine(_directory, key + ".json");

        internal void Commit(PlayerSave next, Dictionary<string, object> staged = null, bool prune = false)
        {
            if (staged != null)
            {
                _keys = null;
                foreach (var resource in staged)
                {
                    // Only keys resolved by the contract become file names.
                    PlayerSave.WriteAtomic(ResourceFile(resource.Key), next.Session.Resources[resource.Key]);
                    _installed.Add(resource.Key, resource.Value);
                }
            }
            if (next.Session.Resources != null) next.Session.Resources = null;
            next.Write(_path);
            if (prune) Prune(next);
        }

        private void Prune(PlayerSave current)
        {
            try
            {
                var files = Directory.GetFiles(_directory, "golfie_*.json");
                if (files.Length == 0) return;
                var required = new HashSet<string>(StringComparer.Ordinal);
                Include(current);
                foreach (string file in Directory.EnumerateFiles(_directory, "player_*.json"))
                {
                    if (file == _path) continue;
                    var other = JsonConvert.DeserializeObject<PlayerSave>(PlayerSave.ReadFile(file), PlayerSave.JsonSettings);
                    if (other?.Session == null || other.Pending == null) return;
                    Include(other);
                }
                var bundled = new HashSet<string>(_bundled.Version.Split(','), StringComparer.Ordinal);
                foreach (string file in files)
                {
                    string key = Path.GetFileNameWithoutExtension(file);
                    bool included = bundled.Contains(key);
                    if (!included && required.Contains(key)) continue;
                    File.Delete(file);
                    if (!included) _installed.Remove(key);
                }
                _keys = null;
                _bundleReplacesFiles = false;

                void Include(PlayerSave player)
                {
                    if (player.Session == null) return;
                    Keep(player.Session.Selection);
                    foreach (string version in player.Session.RetainedSelections) Keep(version);
                    Keep(player.LocalAttempt?.RulesVersion);
                    foreach (var command in player.Pending) Keep(command?.RulesVersion);
                }

                void Keep(string version)
                {
                    if (version != null) required.UnionWith(version.Split(','));
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                // An unreadable account must never cause another player's resources to be deleted.
            }
        }
    }
}
