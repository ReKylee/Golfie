using Golfie.Advertisements;
using Golfie.Economy;
using Golfie.Leaderboards;
using Golfie.Purchasing;
using Golfie.Save;

namespace Golfie.Services
{
	public static class ServiceProvider
	{
		public static IContentService Content { get; internal set; }
		public static ILeaderboardService Leaderboards { get; internal set; }
		public static IAdsService Ads { get; internal set; }
		public static ISaveService Save { get; internal set; }
		public static ISettingsService Settings { get; internal set; }
		public static IIapService Iap { get; internal set; }
		public static IEconomyService Economy { get; internal set; }
		public static IAccountService Account { get; internal set; }
		public static IAnalyticsService Analytics { get; internal set; }
	}
}
