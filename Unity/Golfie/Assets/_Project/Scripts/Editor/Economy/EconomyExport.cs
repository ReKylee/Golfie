using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace Golfie.Economy.Editor
{
	public static class EconomyExport
	{
		internal static EconomyConfig DefaultConfig =>
			UnityEditor.AssetDatabase.LoadAssetAtPath<EconomyConfig>("Assets/_Project/Data/Config/EconomyConfig.asset");

		public static string ExportJson(this EconomyConfig config)
		{
			if (config.ValidationError() is string error)
				throw new InvalidOperationException(error);

			return JsonConvert.SerializeObject(config.Economy, new JsonSerializerSettings
			{
				ContractResolver = new DefaultContractResolver { IgnoreSerializableAttribute = false }
			});
		}

		internal static string ValidationError(this EconomyConfig config) =>
			config.Economy.RelationshipError() ?? NativeListings.ValidationError(config.Economy.Shop);
	}
}
