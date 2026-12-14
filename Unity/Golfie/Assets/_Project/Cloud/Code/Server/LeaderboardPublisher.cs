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
            string id, string idType, string accessClass, string key, int value, string modifiedDate)
        {
            if (idType != "player" || accessClass != "protected" || string.IsNullOrEmpty(id) ||
                !LeaderboardIds.Contains(key))
                throw new UnauthorizedAccessException("Expected a protected player score.");

            int points = key == LeaderboardIds.Stickers ? WinDefinition.StickerCount(value) : value;
            await _api.Leaderboards.AddLeaderboardPlayerScoreAsync(context, context.ServiceToken,
                Guid.Parse(context.ProjectId), key, id, RankedScore(points, modifiedDate));
        }

        internal static AddLeaderboardScore RankedScore(long points, string modifiedDate)
        {
            if (points is < 1 or > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(points));

            // RFC3339 fractions can exceed DateTimeOffset's seven digits. Convert the whole
            // second to UTC separately to avoid rounding a commit into the following second.
            string fraction = string.Empty;
            int dot = modifiedDate.IndexOf('.');
            if (dot >= 0)
            {
                int end = dot + 1;
                while (end < modifiedDate.Length && char.IsDigit(modifiedDate[end])) ++end;
                fraction = modifiedDate.Substring(dot + 1, end - dot - 1);
                modifiedDate = modifiedDate.Remove(dot, end - dot);
            }
            var utc = DateTimeOffset.Parse(modifiedDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            var time = new LeaderboardTime
            {
                Utc = utc.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + fraction.PadRight(9, '0')
            };

            // UGS sorts by double. Keep most ties in native order and use the exact time only
            // where equal scores would otherwise be ordered by Trigger delivery.
            double seconds = utc.ToUnixTimeSeconds();
            if (fraction.Length != 0) seconds += double.Parse("0." + fraction, CultureInfo.InvariantCulture);
            return new AddLeaderboardScore(points + Math.Clamp(1 - seconds / 4_294_967_296d, 0, 0.75), time);
        }
    }
}
