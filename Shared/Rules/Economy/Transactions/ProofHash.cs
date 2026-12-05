using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Golfie.Economy
{
    public static class ProofHash
    {
        public static string Account(string playerId)
        {
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes, new UTF8Encoding(false, true));
            writer.Write("Golfie.Account/v1");
            writer.Write(playerId);
            return Encode(Digest(writer));
        }

        // Bind the integrity token to the scoped account and the original, unmodified store evidence.
        public static string Purchase(string playerId, string catalogListingId, string uSku, string evidence)
        {
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes, new UTF8Encoding(false, true));
            writer.Write("Golfie.Purchase/v2");
            writer.Write(playerId);
            writer.Write(catalogListingId);
            writer.Write(uSku);
            writer.Write(evidence);
            return Encode(Digest(writer));
        }

        // Google Play account IDs and purchase keys use uppercase hex SHA-256.
        internal static string Fingerprint(string value)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }

        internal static string Encode(byte[] digest) =>
            Convert.ToBase64String(digest).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        internal static byte[] Digest(BinaryWriter writer)
        {
            Stream bytes = writer.BaseStream;
            bytes.Position = 0;
            using var sha = SHA256.Create();
            return sha.ComputeHash(bytes);
        }
    }
}
