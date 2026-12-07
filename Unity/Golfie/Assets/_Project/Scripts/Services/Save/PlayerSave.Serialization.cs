using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace Golfie.Save
{
    internal sealed partial class PlayerSave
    {
        private const int MaximumBytes = 4 * 1024 * 1024;
        private static readonly JsonSerializerSettings JsonSettings = new()
        {
            TypeNameHandling = TypeNameHandling.None,
            MaxDepth = 32,
            MissingMemberHandling = MissingMemberHandling.Error
        };

        internal static PlayerSave Read(string path, string environment, string playerId)
        {
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return New(environment, playerId);
            try { return ReadFile(path, environment, playerId); }
            catch (Exception error) when (error is IOException or JsonException or InvalidDataException)
            {
                if (File.Exists(path + ".bak")) return ReadFile(path + ".bak", environment, playerId);
                throw new InvalidDataException("The saved commands could not be read. The original file was preserved.", error);
            }
        }

        private static PlayerSave ReadFile(string path, string environment, string playerId)
        {
            if (new FileInfo(path).Length > MaximumBytes)
                throw new InvalidDataException("The local save exceeds its size limit.");
            var saved = JsonConvert.DeserializeObject<PlayerSave>(File.ReadAllText(path), JsonSettings);
            if (saved == null || saved.PlayerId != playerId || saved.Environment != environment)
                throw new InvalidDataException("The local save does not belong to this player.");
            saved.Validate();
            ValidateDefinitions(saved.Session);
            return saved;
        }

        internal static PlayerSave New(string environment, string playerId)
        {
            var saved = new PlayerSave { Environment = environment, PlayerId = playerId };
            saved.Validate();
            return saved;
        }

        internal void Write(string path)
        {
            Validate();
            byte[] bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(this, JsonSettings));
            if (bytes.Length > MaximumBytes) throw new InvalidDataException("The local save exceeds its size limit.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temporary = path + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
            else File.Move(temporary, path);
        }
    }
}
