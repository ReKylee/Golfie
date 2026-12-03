using System;
#if GOLFIE_CLOUD
using System.Text.Json.Serialization;
#else
using Newtonsoft.Json;
#endif

namespace Golfie.Economy
{
    public enum EconomyStatus { Invalid, Applied, Rejected, Conflict, RulesChanged, Unverified }

    public readonly struct EconomyReceipt
    {
        public EconomyStatus Status { get; }
        public Guid RequestId { get; }
        public long Revision { get; }
        public string RequestHash { get; }
        public EconomyAction Action { get; }
        public int RulesVersion { get; }
        public AttemptState Attempt { get; }
        public int CoinsDelta { get; }
        public int DiamondsDelta { get; }
        public string ResourceId { get; }
        public WinPayout Win { get; }
        public int ExtraMoves { get; }

        [JsonConstructor]
        public EconomyReceipt(EconomyStatus status, Guid requestId, long revision = default,
            string requestHash = default, EconomyAction action = default, int rulesVersion = default,
            AttemptState attempt = default, int coinsDelta = default, int diamondsDelta = default,
            string resourceId = default, WinPayout win = default, int extraMoves = default)
        {
            Status = status;
            RequestId = requestId;
            Revision = revision;
            RequestHash = requestHash;
            Action = action;
            RulesVersion = rulesVersion;
            Attempt = attempt;
            CoinsDelta = coinsDelta;
            DiamondsDelta = diamondsDelta;
            ResourceId = resourceId;
            Win = win;
            ExtraMoves = extraMoves;
        }
    }
}
