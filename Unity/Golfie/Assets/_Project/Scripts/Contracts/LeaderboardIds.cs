namespace Golfie.Contracts
{
    /// <summary>
    /// Each board listens to its own protected Cloud Save key.
    /// </summary>
    public static class LeaderboardIds
    {
        public const string Xp = "xp";
        public const string Stars = "stars";
        public const string Stickers = "stickers";

        public static bool Contains(string key) => key is Xp or Stars or Stickers;
    }

    /// <summary>
    /// Fixed-width UTC commit time in the leaderboard entry's metadata. A string preserves
    /// nanoseconds across JSON transports that read numbers as doubles.
    /// </summary>
    [System.Serializable]
    public struct LeaderboardTime
    {
        public string Utc;
    }
}
