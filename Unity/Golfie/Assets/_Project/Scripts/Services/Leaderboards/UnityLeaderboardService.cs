using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Leaderboards;
using Unity.Services.Leaderboards.Exceptions;
using Unity.Services.Leaderboards.Models;

namespace Golfie.Leaderboards
{
    public sealed class UnityLeaderboardService : ILeaderboardService
    {
        public async Task<RankedPlayer[]> GetAsync(string boardId, bool aroundPlayer)
        {
            var auth = AuthenticationService.Instance;
            if (!auth.IsAuthorized) throw new InvalidOperationException("Rankings require sign-in.");
            string player = auth.PlayerId;
            var boards = LeaderboardsService.Instance;
            List<LeaderboardEntry> entries;
            try
            {
                entries = aroundPlayer
                    ? (await boards.GetPlayerRangeAsync(boardId, new GetPlayerRangeOptions { RangeLimit = 4 })).Results
                    : (await boards.GetScoresAsync(boardId, new GetScoresOptions { Limit = 100 })).Results;
            }
            catch (LeaderboardsException error) when (aroundPlayer && error.Reason == LeaderboardsExceptionReason.EntryNotFound)
            {
                return Array.Empty<RankedPlayer>();
            }

            if (!auth.IsAuthorized || auth.PlayerId != player) throw new OperationCanceledException();
            var rows = new RankedPlayer[entries.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                var entry = entries[i];
                // Unity ranks start at zero. The score's fractional part only breaks ties.
                rows[i] = new RankedPlayer(entry.Rank + 1, entry.PlayerName, (int)entry.Score, entry.PlayerId == player);
            }
            return rows;
        }
    }
}
