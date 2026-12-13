using System;
using System.Globalization;
using System.Threading.Tasks;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.Leaderboards.Model;
using Golfie.Contracts;

namespace Golfie.Cloud
{
    /// <summary>
    /// Publishes the protected value carried by a Cloud Save Trigger. Best Score makes retries and
    /// out-of-order deliveries safe without reading the player's save or recording a second receipt.
    /// </summary>
    public sealed class LeaderboardPublisher
    {
        private readonly IGameApiClient _api;

        public LeaderboardPublisher(IGameApiClient api) => _api = api;

        [CloudCodeFunction("PublishScore", Access.Service)]
        public async Task PublishScore([CloudCodeService] IExecutionContext context,
            string id, string idType, string accessClass, string key, long value, string modifiedDate)
        {
            if (idType != "player" || accessClass != "protected" || string.IsNullOrEmpty(id) ||
                key is not (LeaderboardIds.Xp or LeaderboardIds.Stars or LeaderboardIds.Stickers))
                throw new UnauthorizedAccessException("Expected a protected player score.");

            var achieved = DateTimeOffset.Parse(modifiedDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            await _api.Leaderboards.AddLeaderboardPlayerScoreAsync(context, context.ServiceToken,
                Guid.Parse(context.ProjectId), key, id, new AddLeaderboardScore(RankedScore(value, achieved)));
        }

        internal static double RankedScore(long points, DateTimeOffset achieved)
        {
            if (points is < 1 or > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(points));
            // The integer part is always the total. Earlier commits win ties even if their Trigger
            // arrives later. The fractional part spans the unsigned Unix seconds range (until 2106).
            const double seconds = 4_294_967_296d;
            return points + Math.Clamp(1 - (achieved - DateTimeOffset.UnixEpoch).TotalSeconds / seconds, 0, 0.75);
        }
    }
}
