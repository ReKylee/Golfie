using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Golfie.Contracts;
using Golfie.Save;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;

namespace Golfie.Cloud
{
    public sealed partial class PlayerEconomy
    {
        /// <summary>
        /// Reserves a placement against the current protected player and the active round's accepted rules.
        /// </summary>
        [CloudCodeFunction("PrepareAd", Access.Player)]
        public async Task<string> PrepareAd([CloudCodeService] IExecutionContext context,
            [CloudCodeService] IGameApiClient api, [CloudCodeService] RulesResolver resolver,
            [CloudCodeService] GooglePlayServices google, AdPlacement placement, string integrityToken)
        {
            var (player, profile) = Player(context);
            if ((uint)placement > (uint)AdPlacement.Interstitial) return string.Empty;
            if (!await VerifyRequestAsync(RequestFingerprint.RequiresIntegrity(context.EnvironmentId), integrityToken,
                async () => await (await google.GetAsync(context)).VerifyIntegrityAsync(
                    RequestFingerprint.PrepareAd(profile, placement), integrityToken)))
                throw new UnauthorizedAccessException("Google Play integrity verification failed.");

            var data = await PlayerData.ReadAsync(api, context, player,
                AdvertisementLedger.Keys(placement, reserving: true));
            if (data.RevisionLock == null || data.LoadRecord(AdvertisementLedger.Key) is not { } ledger) return string.Empty;

            string attempt = placement is AdPlacement.Undo or AdPlacement.Continue
                ? data.LoadRecord(SaveKeys.Attempt)?.RulesVersion : null;
            var (active, assignment, deadlines, round) = await resolver.ActiveAsync(context, attempt);
            string ticket = ledger.Prepare(data, active.Definition.Advertising, round.Definition, placement,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds(), deadlines.GetValueOrDefault("advertising"), assignment);
            if (ticket == null || data.Changes.Count > 0 && !await data.CommitAsync(api, context, player))
                return string.Empty;
            return ticket;
        }
    }

    /// <summary>
    /// Only the authenticated callback ingress may submit verified LevelPlay events.
    /// </summary>
    public sealed class AdCallbacks
    {
        private readonly IGameApiClient _api;
        private readonly IPushClient _push;

        public AdCallbacks(IGameApiClient api, IPushClient push)
        {
            _api = api;
            _push = push;
        }

        [CloudCodeFunction("ConfirmLevelPlayReward", Access.Service)]
        public async Task<bool> ConfirmLevelPlayReward([CloudCodeService] IExecutionContext context,
            string playerId, AdPlacement placement, string ticketId, string eventId)
        {
            if (!string.IsNullOrEmpty(context.PlayerId) || string.IsNullOrEmpty(context.ServiceToken))
                throw new UnauthorizedAccessException("The reward callback requires a service identity.");
            if ((uint)placement >= (uint)AdPlacement.Interstitial ||
                string.IsNullOrWhiteSpace(playerId) || playerId.Length > 128 ||
                eventId is not { Length: > 0 and <= 128 } || !Guid.TryParseExact(ticketId, "N", out _))
                return false;
            var data = await PlayerData.ReadAsync(_api, context, playerId,
                AdvertisementLedger.Keys(placement, reserving: false));
            var ledger = data.LoadRecord(AdvertisementLedger.Key);
            if (ledger == null || data.RevisionLock == null || !ledger.Confirm(data, placement, ticketId,
                eventId, DateTimeOffset.UtcNow.ToUnixTimeSeconds())) return false;
            if (data.Changes.Count == 0) return true;
            if (!await data.CommitAsync(_api, context, playerId)) return false;
            await PlayerData.PushChangesAsync(_push, context, playerId);
            return true;
        }
    }
}
