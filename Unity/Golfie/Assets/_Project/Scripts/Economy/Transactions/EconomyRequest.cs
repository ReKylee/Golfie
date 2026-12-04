using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
#if GOLFIE_CLOUD
using System.Text.Json.Serialization;
#else
using Newtonsoft.Json;
#endif

namespace Golfie.Economy
{
    public enum EconomyAction
    {
        Begin = 1, Win = 2, Abandon = 3, Continue = 4, Undo = 5, HoleMagnet = 6,
        DailyGift = 7, Buy = 8, Upgrade = 9
    }

    // Wire contract. Proof travels separately so a retry can use a fresh Play Integrity token.
    public readonly struct EconomyRequest
    {
        public Guid RequestId { get; }
        public long ExpectedRevision { get; }
        public int RulesVersion { get; }
        public EconomyAction Action { get; }
        public Guid AttemptId { get; }
        public int CourseId { get; }
        public int RemainingMoves { get; }
        public int CoinPickups { get; }
        public int StickerBits { get; }
        public int Tier { get; }
        public string PurchaseId { get; }
        public string EvidenceHash { get; }

        [JsonConstructor]
        public EconomyRequest(Guid requestId, long expectedRevision, int rulesVersion, EconomyAction action,
            Guid attemptId = default, int courseId = 0, int remainingMoves = 0, int coinPickups = 0,
            int stickerBits = 0, int tier = 0, string purchaseId = null, string evidenceHash = null)
        {
            RequestId = requestId;
            ExpectedRevision = expectedRevision;
            RulesVersion = rulesVersion;
            Action = action;
            AttemptId = attemptId;
            CourseId = courseId;
            RemainingMoves = remainingMoves;
            CoinPickups = coinPickups;
            StickerBits = stickerBits;
            Tier = tier;
            PurchaseId = purchaseId;
            EvidenceHash = evidenceHash;
        }

        internal bool Valid =>
            RequestId != Guid.Empty && ExpectedRevision >= 0 && RulesVersion > 0 &&
            Action >= EconomyAction.Begin && Action <= EconomyAction.Upgrade &&
            (Action == EconomyAction.Begin ? CourseId > 0 : CourseId == 0) &&
            (Action == EconomyAction.Win || (RemainingMoves == 0 && CoinPickups == 0 && StickerBits == 0)) &&
            (Action == EconomyAction.Upgrade || Tier == 0) &&
            (Action == EconomyAction.Buy
                ? !string.IsNullOrWhiteSpace(PurchaseId) && PurchaseId.Length <= 128
                : string.IsNullOrEmpty(PurchaseId)) &&
            (string.IsNullOrEmpty(EvidenceHash) || EvidenceHash.Length == 43);

        // Version this encoding whenever the command changes. Strings are length-prefixed UTF-8.
        public string Hash(string playerId)
        {
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes, new UTF8Encoding(false, true));
            writer.Write("Golfie.Economy/v2");
            writer.Write(playerId);
            writer.Write(RequestId.ToByteArray());
            writer.Write(ExpectedRevision);
            writer.Write(RulesVersion);
            writer.Write((int)Action);
            writer.Write(AttemptId.ToByteArray());
            writer.Write(CourseId);
            writer.Write(RemainingMoves);
            writer.Write(CoinPickups);
            writer.Write(StickerBits);
            writer.Write(Tier);
            writer.Write(PurchaseId ?? "");
            writer.Write(EvidenceHash ?? "");
            writer.Flush();
            bytes.Position = 0;
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
