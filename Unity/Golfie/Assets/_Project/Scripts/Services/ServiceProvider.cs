using System.Runtime.CompilerServices;
using _Project.Scripts.Services.Config;
using _Project.Scripts.Services.Settings;
using Golfie.Economy;
using Golfie.Save;

[assembly: InternalsVisibleTo("Golfie.PlayMode.Tests")]

namespace _Project.Scripts.Services
{
	public static class ServiceProvider
	{
		public static IConfigService Config { get; internal set; }
		public static ISaveService Save { get; internal set; }
		public static ISettingsService Settings { get; internal set; }
		public static IEconomyService Economy { get; internal set; }
	}
}