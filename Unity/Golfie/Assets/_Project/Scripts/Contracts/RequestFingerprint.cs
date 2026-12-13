using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Golfie.Contracts
{
    public static class RequestFingerprint
    {
        public static string AccountId(string profileKey) => Hex(Digest(Encoding.UTF8.GetBytes(profileKey)));
        public static string PurchaseToken(string token) => Base64Url(Digest(Encoding.UTF8.GetBytes(token)));

        // The server always supplies its execution context. A client can only decide whether to request a proof.
        public static bool RequiresIntegrity(string environmentId) =>
            environmentId != "9e05e5a7-8e42-44db-8757-402e8df10330";

        public static string Session(string profileKey, long knownRevision, string receiptIdOrClaimHash, bool hasMorePending) => Hash(writer =>
        {
            writer.Write("Golfie.Session");
            writer.Write(profileKey);
            writer.Write(knownRevision);
            writer.Write(receiptIdOrClaimHash ?? "");
            writer.Write(hasMorePending);
        });

        public static string Batch(string profileKey, ExecuteBatchRequest request) => Hash(writer =>
        {
            writer.Write("Golfie.Batch");
            writer.Write(profileKey);
            writer.Write(request.BatchId ?? "");
            writer.Write(request.ExpectedRevision);
            writer.Write(request.Commands?.Length ?? 0);
            if (request.Commands == null) return;
            foreach (var command in request.Commands)
            {
                writer.Write(command.Id ?? "");
                writer.Write((int)command.Kind);
                writer.Write(command.RulesVersion ?? "");
                writer.Write(command.AttemptId ?? "");
                writer.Write(command.CourseId ?? "");
                writer.Write(command.RemainingMoves);
                writer.Write(command.CoinPickups);
                writer.Write(command.StickerBits);
                writer.Write(command.Tier);
                writer.Write(command.AbilityId ?? "");
                writer.Write(command.CatalogListingId ?? "");
                writer.Write(command.USku ?? "");
                writer.Write(command.OfflineSlot);
            }
        });

        public static string PrepareAd(string profileKey, AdPlacement placement) => Hash(writer =>
        {
            writer.Write("Golfie.PrepareAd");
            writer.Write(profileKey);
            writer.Write((int)placement);
        });

        public static string Checkout(string profileKey, PreparePurchaseRequest request) => Hash(writer =>
        {
            writer.Write("Golfie.Checkout");
            writer.Write(profileKey);
            writer.Write(request.RequestId ?? "");
            writer.Write(request.ExpectedRulesVersion ?? "");
            writer.Write(request.CatalogListingId ?? "");
            writer.Write(request.USku ?? "");
        });

        public static string Redeem(string profileKey, RedeemPurchaseRequest request) => Hash(writer =>
        {
            writer.Write("Golfie.Redeem");
            writer.Write(profileKey);
            writer.Write(request.ProfileId ?? "");
            writer.Write(request.PurchaseToken ?? "");
        });

        private static string Hash(Action<BinaryWriter> write)
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, new UTF8Encoding(false, true), true))
                write(writer);
            using var sha = SHA256.Create();
            return Base64Url(sha.ComputeHash(stream.GetBuffer(), 0, checked((int)stream.Length)));
        }

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(bytes);
        }

        private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "");
    }
}
