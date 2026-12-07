using System.Runtime.CompilerServices;
using Golfie.Economy;
using Golfie.Purchasing;
using Golfie.Save;

[assembly: InternalsVisibleTo("Golfie.PlayMode.Tests")]
[assembly: InternalsVisibleTo("Golfie.EditMode.Tests")]

namespace Golfie.Services
{
	public static class ServiceProvider
	{

		public static ISaveService Save { get; internal set; }
		public static ISettingsService Settings { get; internal set; }
		public static IIapService Iap { get; internal set; }
		public static IEconomyService Economy { get; internal set; }
		public static IAccountService Account { get; internal set; }
		public static IAnalyticsService Analytics { get; internal set; }
	}
}
