using System;
using Golfie.Economy;

namespace _Project.Scripts.Services.Config
{
	public sealed class ScriptableObjectConfigService : IConfigService
	{
		private readonly EconomyConfig _economy;

		public ScriptableObjectConfigService(EconomyConfig economy)
		{
			if (!economy)
				throw new ArgumentNullException(nameof(economy));
			_economy = economy;
		}

		public Economy Economy => _economy.Economy;
	}
}