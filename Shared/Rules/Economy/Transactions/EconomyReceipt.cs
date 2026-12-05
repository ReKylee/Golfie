using System;
#if GOLFIE_CLOUD
using System.Text.Json.Serialization;
#else
using Newtonsoft.Json;
#endif

namespace Golfie.Economy
{
    public enum EconomyStatus { Invalid, Applied, Rejected, Conflict, RulesChanged, Unverified, Pending }

    public readonly struct EconomyReceipt
    {
        public EconomyStatus Status { get; }
        public Guid RequestId { get; }
        public long Revision { get; }
        public string RequestHash { get; }
        public EconomyAction Action { get; }
        public int RulesVersion { get; }
        public AttemptState Attempt { get; }
        public OfflineBatch Offline { get; }
        // A client can confirm a lost win reply even after a purchase advances the revision.
        public string LastWinHash { get; }
        public Currency CoinsDelta { get; }
        private readonly Currency _diamondsDelta;
        public Currency DiamondsDelta => _diamondsDelta == default ? Currency.Diamonds(0) : _diamondsDelta;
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
        public WinPayout Win { get; }
        public int ExtraMoves { get; }

        [JsonConstructor]
        public EconomyReceipt(EconomyStatus status, Guid requestId, long revision = default,
            string requestHash = default, EconomyAction action = default, int rulesVersion = default,
            AttemptState attempt = default, Currency coinsDelta = default, Currency diamondsDelta = default,
            string catalogListingId = null, string uSku = null, WinPayout win = default, int extraMoves = default,
            OfflineBatch offline = default, string lastWinHash = null)
        {
            if (status == EconomyStatus.Applied && action is EconomyAction.Buy or EconomyAction.Redeem &&
                (!Shop.IsListingId(catalogListingId) || !Item.IsUSku(uSku)))
                throw new ArgumentException("An applied purchase requires a valid catalogListingId and uSKU.");

            Status = status;
            RequestId = requestId;
            Revision = revision;
            RequestHash = requestHash;
            Action = action;
            RulesVersion = rulesVersion;
            Attempt = attempt;
            Offline = offline;
            LastWinHash = lastWinHash;
            // An omitted delta is default(Currency), which is zero Coins.
            if (coinsDelta.Type != CurrencyType.Coins || (diamondsDelta != default && diamondsDelta.Type != CurrencyType.Diamonds))
                throw new ArgumentException("Receipt deltas must match their currency.");
            CoinsDelta = coinsDelta;
            _diamondsDelta = diamondsDelta.Amount == 0 ? default : diamondsDelta;
            CatalogListingId = catalogListingId;
            USku = uSku;
            Win = win;
            ExtraMoves = extraMoves;
        }
    }
}
