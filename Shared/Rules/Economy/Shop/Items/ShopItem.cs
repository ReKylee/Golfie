using System.Collections.Generic;
using System.Runtime.Serialization;
using Golfie.Save;
#if !GOLFIE_CLOUD
using UnityEngine;
#endif

namespace Golfie.Economy
{
	// The Unity assembly adds the cosmetic prefab and Inspector fields.
	[DataContract]
	public sealed partial class Skin : ShopItem { }

	[DataContract]
#if !GOLFIE_CLOUD
	[CreateAssetMenu(menuName = "Golfie/Shop Item")]
#endif
	public class ShopItem : Item
	{
#if UNITY_EDITOR
		[Newtonsoft.Json.JsonProperty("__type", Order = -2)]
		private string Contract => $"{GetType().Name}:#{GetType().Namespace}";
#endif

#if !GOLFIE_CLOUD
		internal virtual bool ContentAvailable => true;
#endif

		internal virtual IEnumerable<(ProgressKey<int> Key, int Amount, int Limit)> Grants
		{
			get { yield return (SaveKeys.ItemCount(USku), 1, 1); }
		}

		/// <summary>
		/// Checks whether the player can receive the entire payout before starting checkout.
		/// </summary>
		internal bool CanReceive(ISaveReader store) => TryGrant(store, null);

		// Stage the entire payout. The caller commits only if every grant succeeds.
		internal bool TryGrant(ISaveReader store, Dictionary<ProgressKey<int>, int> changes, bool paid = false)
		{
			foreach (var (key, amount, limit) in Grants)
			{
				int current = store.Load(key);
				// Ownership may change after checkout. A verified order still owes the other grants.
				if (paid && limit == 1 && amount == 1 && current == 1)
					continue;
				if (amount <= 0 || amount > limit || current < 0 || current > limit - amount)
					return false;
				changes?.Add(key, current + amount);
			}
			return true;
		}
	}
}
