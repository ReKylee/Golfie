using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Golfie.Contracts;
using Unity.Services.Authentication;
using Unity.Services.Leaderboards;
using Unity.Services.Leaderboards.Exceptions;
using Unity.Services.Leaderboards.Models;
using UnityEngine;

[assembly: InternalsVisibleTo("Golfie.PlayMode.Tests")]

namespace Golfie.Leaderboards
{
    public sealed class UnityLeaderboardService : ILeaderboardService
    {
        private const int Top = 100;
        private const int Neighbours = 4;
        private const int PageLimit = 1000;

        public async Task<RankedPlayer[]> GetAsync(string boardId, bool aroundPlayer)
        {
            var auth = AuthenticationService.Instance;
            if (!auth.IsAuthorized) throw new InvalidOperationException("Rankings require sign-in.");
            string player = auth.PlayerId;
            var boards = LeaderboardsService.Instance;
            try
            {
                // One extra row at each open edge detects ties that span pages.
                List<LeaderboardEntry> entries;
                LeaderboardEntry centre = null;
                bool more;
                if (aroundPlayer)
                {
                    entries = (await boards.GetPlayerRangeAsync(boardId,
                        new GetPlayerRangeOptions { RangeLimit = Neighbours + 1, IncludeMetadata = true })).Results;
                    centre = entries.Find(entry => entry.PlayerId == player);
                    if (centre == null) return Array.Empty<RankedPlayer>();
                    more = entries[^1].Rank == centre.Rank + Neighbours + 1;
                }
                else
                {
                    var top = await boards.GetScoresAsync(boardId,
                        new GetScoresOptions { Limit = Top + 1, IncludeMetadata = true });
                    entries = top.Results;
                    if (entries.Count == 0) return Array.Empty<RankedPlayer>();
                    more = entries.Count < top.Total;
                }

                int best = centre?.Rank ?? 0;
                int worst = best;
                while (auth.IsAuthorized && auth.PlayerId == player)
                {
                    int offset = entries[0].Rank;
                    // A player can move to either end of their tie, so include neighbours
                    // of both ends before resolving the player-centred window.
                    if (aroundPlayer)
                    {
                        while (best > offset && entries[best - offset - 1].Score == centre.Score) --best;
                        while (worst < entries[^1].Rank && entries[worst - offset + 1].Score == centre.Score) ++worst;
                    }
                    int first = best - offset - Neighbours;
                    int last = aroundPlayer ? worst - offset + Neighbours : Top - 1;
                    bool above = offset > 0 && (first <= 0 || entries[0].Score == entries[first].Score);
                    bool below = more && (last >= entries.Count - 1 || entries[^1].Score == entries[last].Score);
                    if (!above && !below) return Rank(entries, player, centre);

                    // Overlap the boundary so a moving board cannot silently duplicate that player.
                    var boundary = above ? entries[0] : entries[^1];
                    int growth = Math.Min(entries.Count, PageLimit - 1);
                    if (above) growth = Math.Min(growth, offset);
                    int start = above ? offset - growth : boundary.Rank;
                    var page = await boards.GetScoresAsync(boardId,
                        new GetScoresOptions { Offset = start, Limit = growth + 1, IncludeMetadata = true });
                    int overlap = above ? growth : 0;
                    if (page.Results.Count <= overlap || page.Results[overlap].PlayerId != boundary.PlayerId ||
                        page.Results[overlap].Score != boundary.Score)
                        throw new InvalidOperationException("Standings changed during the request.");
                    if (!above) more = page.Results.Count > 1 && start + page.Results.Count < page.Total;
                    page.Results.RemoveAt(overlap);
                    entries.InsertRange(above ? 0 : entries.Count, page.Results);
                }
                throw new OperationCanceledException();
            }
            catch (LeaderboardsException error) when (aroundPlayer && error.Reason == LeaderboardsExceptionReason.EntryNotFound)
            {
                return Array.Empty<RankedPlayer>();
            }
        }

        internal static RankedPlayer[] Rank(List<LeaderboardEntry> entries, string player, LeaderboardEntry centre)
        {
            int offset = entries[0].Rank;
            for (int start = 0, end; start < entries.Count; start = end)
            {
                end = start + 1;
                while (end < entries.Count && entries[end].Score == entries[start].Score) ++end;
                if (end == start + 1) continue;

                var tied = new (string Time, LeaderboardEntry Entry)[end - start];
                for (int i = 0; i < tied.Length; ++i)
                {
                    var entry = entries[start + i];
                    tied[i] = (JsonUtility.FromJson<LeaderboardTime>(entry.Metadata).Utc, entry);
                }
                Array.Sort(tied, static (a, b) =>
                {
                    int time = string.CompareOrdinal(a.Time, b.Time);
                    return time != 0 ? time : a.Entry.Rank.CompareTo(b.Entry.Rank);
                });
                for (int i = 0; i < tied.Length; ++i) entries[start + i] = tied[i].Entry;
            }

            int index = centre == null ? 0 : entries.IndexOf(centre);
            int first = Math.Max(0, index - Neighbours);
            int limit = centre == null ? Top : index + Neighbours + 1;
            var rows = new RankedPlayer[Math.Min(entries.Count, limit) - first];
            for (int i = 0; i < rows.Length; i++)
            {
                var entry = entries[first + i];
                // Unity ranks start at zero. The score's fractional part only breaks ties.
                rows[i] = new RankedPlayer(offset + first + i + 1, entry.PlayerName, (int)entry.Score,
                    entry.Tier, entry.PlayerId == player);
            }
            return rows;
        }
    }
}
