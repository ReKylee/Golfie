using System;
using System.IO;
using System.Text;
using Golfie.Courses;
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
        DailyGift = 7, Buy = 8, Upgrade = 9,
        Redeem = 10, // Server-issued receipt only.
        PrepareOffline = 11, OfflineWin = 12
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
#if GOLFIE_CLOUD
        [JsonPropertyName("catalogListingId")]
#else
        [JsonProperty("catalogListingId")]
#endif
        public string CatalogListingId { get; }
#if GOLFIE_CLOUD
        [JsonPropertyName("uSKU")]
#else
        [JsonProperty("uSKU")]
#endif
        public string USku { get; }

        [JsonConstructor]
        public EconomyRequest(Guid requestId, long expectedRevision, int rulesVersion, EconomyAction action,
            Guid attemptId = default, int courseId = 0, int remainingMoves = 0, int coinPickups = 0,
            int stickerBits = 0, int tier = 0, string catalogListingId = null, string uSku = null)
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
            CatalogListingId = catalogListingId;
            USku = uSku;
        }

        // Create once per player action. Retry the same request, including its ID and revision.
        public static EconomyRequest DailyGift(Economy economy, EconomyReceipt last) =>
            new(Guid.NewGuid(), last.Revision, economy.Version, EconomyAction.DailyGift);

        public static EconomyRequest Buy(Economy economy, EconomyReceipt last, WalletOffer offer) =>
            new(Guid.NewGuid(), last.Revision, economy.Version, EconomyAction.Buy,
                catalogListingId: offer.CatalogListingId, uSku: offer.USku);

        public static EconomyRequest Begin(Economy economy, EconomyReceipt last, Course course) =>
            new(Guid.NewGuid(), last.Revision, economy.Version, EconomyAction.Begin, last.Attempt.Id, course.Id);

        // An attempt finishes under the rules it began with, even after a new release.
        public static EconomyRequest Win(EconomyReceipt last, int remainingMoves, int coinPickups, int stickerBits) =>
            new(Guid.NewGuid(), last.Revision, last.Attempt.RulesVersion, EconomyAction.Win,
                last.Attempt.Id, last.Attempt.CourseId, remainingMoves: remainingMoves, coinPickups: coinPickups,
                stickerBits: stickerBits);

        internal bool Valid =>
            RequestId != Guid.Empty && ExpectedRevision >= 0 && RulesVersion > 0 &&
            Action >= EconomyAction.Begin && Action <= EconomyAction.OfflineWin && Action != EconomyAction.Redeem &&
            (Action is EconomyAction.Begin or EconomyAction.Win or EconomyAction.OfflineWin ? CourseId > 0 : CourseId == 0) &&
            (Action is EconomyAction.Win or EconomyAction.OfflineWin || (RemainingMoves == 0 && CoinPickups == 0 && StickerBits == 0)) &&
            (Action == EconomyAction.Upgrade || Tier == 0) &&
            (Action == EconomyAction.Buy
                ? Shop.IsListingId(CatalogListingId) && Item.IsUSku(USku)
                : string.IsNullOrEmpty(CatalogListingId) && string.IsNullOrEmpty(USku));

        // Version this encoding whenever the command changes. Strings are length-prefixed UTF-8.
        public string Hash(string playerId)
        {
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes, new UTF8Encoding(false, true));
            writer.Write("Golfie.Economy/v4");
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
            writer.Write(CatalogListingId ?? "");
            writer.Write(USku ?? "");
            return ProofHash.Encode(ProofHash.Digest(writer));
        }
    }
}
