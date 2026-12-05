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
		public static IConfigService Config { get; internal set; }
		public static ISaveService Save { get; internal set; }
		public static ISettingsService Settings { get; internal set; }
		public static IIapService Iap { get; internal set; }
		public static IEconomyService Economy { get; internal set; }
	}
}