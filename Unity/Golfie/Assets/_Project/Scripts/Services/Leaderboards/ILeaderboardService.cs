using System.Threading.Tasks;

namespace Golfie.Leaderboards
{
    public interface ILeaderboardService
    {
        /// <summary>
        /// Loads the global top 100 or the entries around the current player's rank.
        /// </summary>
        Task<RankedPlayer[]> GetAsync(string boardId, bool aroundPlayer);
    }

    public readonly struct RankedPlayer
    {
        public readonly int Rank;
        public readonly string Name;
        public readonly int Score;
        public readonly bool IsPlayer;

        public RankedPlayer(int rank, string name, int score, bool isPlayer)
        {
            Rank = rank;
            Name = name;
            Score = score;
            IsPlayer = isPlayer;
        }
    }
}
