using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Golfie.Contracts;
using Newtonsoft.Json;

namespace Golfie.Save
{
    internal sealed partial class PlayerSave
    {
        private const int MaximumBytes = 4 * 1024 * 1024;
        internal static readonly JsonSerializerSettings JsonSettings = new()
        {
            TypeNameHandling = TypeNameHandling.None,
            MaxDepth = 32,
            MissingMemberHandling = MissingMemberHandling.Error,
            NullValueHandling = NullValueHandling.Ignore
        };

        internal static PlayerSave Read(string path, string profile, string accountId)
        {
            string staged;
            try { return ReadCheckpoint(path); }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                staged = path + ".tmp";
                if (!File.Exists(staged)) return new PlayerSave();
            }

            // A committed checkpoint always wins. Only a first save can stop between flush and rename.
            PlayerSave recovered;
            try { recovered = ReadCheckpoint(staged); }
            catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException)
            {
                // Preserve the original bytes outside the path reused by the next atomic write.
                File.Move(staged, path + ".incomplete-" + Guid.NewGuid().ToString("N"));
                return new PlayerSave();
            }
            File.Move(staged, path);
            return recovered;

            PlayerSave ReadCheckpoint(string file)
            {
                var saved = JsonConvert.DeserializeObject<PlayerSave>(ReadFile(file), JsonSettings)
                    ?? throw new InvalidDataException("The player checkpoint is empty.");
                if (saved.Session?.ProfileKey != profile || saved.Session.AccountId != accountId)
                    throw new InvalidDataException("The checkpoint belongs to a different player.");
                saved.ValidateCache();
                return saved;
            }
        }

        private void ValidateCache()
        {
            if (Revision < 0 || Pending == null || Values == null || Session.Resources != null ||
                Session.RetainedSelections == null || Session.Progress != null ||
                !EconomyResources.Valid(Session.Selection))
                throw new InvalidDataException("The checkpoint is incomplete.");
            ValidateRound(Attempt, Offline);
            ValidateRound(LocalAttempt, null);
            if (LocalAttempt != null && (!ValidId(LocalPermitId) || LocalSlot < 0 || LocalSlot >= EconomyLimits.OfflineClaims))
                throw new InvalidDataException("The offline round has no valid claim.");

            if (Pending.Count > 0)
            {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var command in Pending)
                    if (!ValidId(command?.Id) || !ids.Add(command.Id) || !EconomyResources.Valid(command.RulesVersion))
                        throw new InvalidDataException("A pending command is incomplete.");
            }
            if (InFlight != null && (!ValidId(InFlight.Id) || InFlight.Revision < 0 || InFlight.Revision > Revision ||
                InFlight.Count < 1 || InFlight.Count > EconomyLimits.BatchCommands || InFlight.Count > Pending.Count ||
                RequestFingerprint.Batch(Session.ProfileKey, Request()) != InFlight.Fingerprint))
                throw new InvalidDataException("The pending request no longer matches the original batch.");
        }

        internal static string ReadFile(string path)
        {
            using var reader = File.OpenText(path);
            if (reader.BaseStream.Length > MaximumBytes)
                throw new InvalidDataException("The checkpoint exceeds its size limit.");
            return reader.ReadToEnd();
        }

        internal void Write(string path) => WriteAtomic(path, JsonConvert.SerializeObject(this, JsonSettings));

        internal static void WriteAtomic(string path, string json)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            if (bytes.Length > MaximumBytes) throw new InvalidDataException("The checkpoint exceeds its size limit.");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
    }
}
