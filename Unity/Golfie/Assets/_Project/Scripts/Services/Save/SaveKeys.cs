#nullable enable

namespace _Project.Scripts.Services.Save
{
    public static class SaveKeys
    {
        public static readonly SaveKey<int> Coins = new("coins", 0);
        public static readonly SaveKey<int> Diamonds = new("diamonds", 0);
        public static readonly SaveKey<int> DailyRewardLastDay = new("daily_last_day", 0);
        public static readonly SaveKey<int> Xp = new("xp", 0);
        public static readonly SaveKey<string> PlayerName = new("player_name", "Guest");
        public static readonly SaveKey<float> MusicVolume = new("music_volume", 1f);
        public static readonly SaveKey<float> SfxVolume = new("sfx_volume", 1f);

        /// <summary>Best stars for a level, 0 until it is won. <paramref name="level" /> is 0-based.</summary>
        public static SaveKey<int> LevelStars(int level) => new($"level_{level}_stars", 0);
    }
}
