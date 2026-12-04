using System;
using System.Globalization;
using Golfie.Economy;

namespace Golfie.Save
{
	public static class SaveKeys
	{
		private const string Prefix = "eco_v2_";

		public static readonly ProgressKey<EconomyReceipt> LastReceipt = new(Prefix + "receipt", default);
		public static readonly ProgressKey<int> Coins = Progress("coins");
		public static readonly ProgressKey<int> Diamonds = Progress("diamonds");
		public static readonly ProgressKey<int> Experience = Progress("xp");
		public static readonly ProgressKey<int> ClubTier = Progress("club_tier");
		public static readonly ProgressKey<int> Stickers = Progress("stickers");
		public static readonly ProgressKey<int> GiftDay = Progress("daily_streak");
		public static readonly ProgressKey<int> DailyRewardLastDay = Progress("daily_last_day", -1);
		public static readonly ProgressKey<int> FreeUndosUsed = Progress("free_undos_used");
		public static readonly ProgressKey<int> FreeMagnetsUsed = Progress("free_magnets_used");
		public static readonly ProgressKey<int> LastFreeUndoWeek = Progress("last_free_undo_week", -1);
		public static readonly ProgressKey<int> LastFreeMagnetWeek = Progress("last_free_magnet_week", -1);

		private static ProgressKey<int> Progress(string name, int fallback = 0) => new(Prefix + name, fallback);

		public static CourseKeys Course(int id) => new(id);

		public readonly struct CourseKeys
		{
			internal CourseKeys(int id)
			{
				BestStars = Progress("course_" + id.ToString(CultureInfo.InvariantCulture) + "_stars");
			}

			public ProgressKey<int> BestStars { get; }
		}

		public static ProgressKey<int> OwnsSkin(string id) => Progress("owned_skin_" + id);

		public static ProgressKey<int> Balance(CurrencyType type) => type switch
		{
			CurrencyType.Coins => Coins,
			CurrencyType.Diamonds => Diamonds,
			_ => throw new ArgumentOutOfRangeException(nameof(type))
		};

		public static readonly PreferenceKey<string> PlayerName = new("player_name", "Guest");

		private static readonly PreferenceKey<float> MusicVolume = new("music_volume", 1f);
		private static readonly PreferenceKey<float> SfxVolume = new("sfx_volume", 1f);

		public static PreferenceKey<float> Volume(string groupName) => groupName switch
		{
			"Music" => MusicVolume,
			"SFX"   => SfxVolume,
			_       => throw new ArgumentException($"Unknown mixer group: {groupName}", nameof(groupName))
		};
	}
}
