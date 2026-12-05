using System;
using System.Collections.Generic;
using System.Globalization;
using Golfie.Economy;

namespace Golfie.Save
{
	public static class SaveKeys
	{
		internal const string Prefix = "eco_v2_";

		public static readonly ProgressKey<EconomyReceipt> LastReceipt = new(Prefix + "receipt", default);
		public static readonly ProgressKey<int> Coins = Progress("coins");
		public static readonly ProgressKey<int> Diamonds = Progress("diamonds");
		public static readonly ProgressKey<int> Experience = Progress("xp");
		public static readonly ProgressKey<int> ClubTier = Progress("club_tier");
		public static readonly ProgressKey<int> Stickers = Progress("stickers");
		public static readonly ProgressKey<int> GiftDay = Progress("daily_streak");
		public static readonly ProgressKey<int> DailyRewardLastDay = Progress("daily_last_day", -1);

		private static ProgressKey<int> Progress(string name, int fallback = 0) => new(Prefix + name, fallback);

		public static ProgressKey<int> BestStars(int courseId) =>
			Progress("course_" + courseId.ToString(CultureInfo.InvariantCulture) + "_stars");

		// Whole UTC seconds from 2020 fit in the integer progress store until 2088.
		internal static readonly DateTimeOffset FirstWinEpoch = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

		public static ProgressKey<int> FirstWinTime(int courseId) =>
			Progress("course_" + courseId.ToString(CultureInfo.InvariantCulture) + "_first_win");

		// Cloud Save keys exclude dots. Valid uSKUs exclude underscores, so this is lossless.
		private static string SkuKey(string uSku) => uSku.Replace('.', '_');

		public static ProgressKey<int> ItemCount(string uSku) => Progress("item_" + SkuKey(uSku));

		internal static (ProgressKey<int> Used, ProgressKey<int> Week) FreeUses(Booster booster)
		{
			string sku = SkuKey(booster.USku);
			return (Progress("free_used_" + sku), Progress("free_week_" + sku, -1));
		}

		public static ProgressKey<int> Balance(CurrencyType type) => type switch
		{
			CurrencyType.Coins => Coins,
			CurrencyType.Diamonds => Diamonds,
			_ => throw new ArgumentOutOfRangeException(nameof(type))
		};

		public static Currency LoadBalance(this ISaveReader store, CurrencyType type) =>
			new(type, store.Load(Balance(type)));

		internal static Currency BalanceDelta(this ISaveReader store, CurrencyType type,
			IReadOnlyDictionary<ProgressKey<int>, int> changes) =>
			changes.TryGetValue(Balance(type), out int next)
				? new Currency(type, next) - store.LoadBalance(type)
				: new Currency(type, 0);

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
