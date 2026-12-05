using System;
using System.Runtime.Serialization;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[DataContract]
#if !GOLFIE_CLOUD
	[CreateAssetMenu(menuName = "Golfie/Gameplay/Booster")]
#endif
	public sealed class Booster : Item
	{
		[LabelText("Coins per use"), Tooltip("Cost per use after free uses run out.")]
		[DataMember(Name = nameof(Price), IsRequired = true), SerializeField]
		[FixedCurrency(CurrencyType.Coins, 1)] private Currency price = default;
		[LabelText("Starting free uses"), Tooltip("Free uses granted to a new player.")]
		[DataMember(Name = nameof(InitialFreeUses), IsRequired = true), SerializeField]
		[MinValue(0)] private int initialFreeUses = default;
		[LabelText("Weekly refill target"), Tooltip("On Mondays (UTC), top up free uses to this minimum. Players keep any extra uses.")]
		[MinValue(0), MaxValue(nameof(InitialFreeUses))]
		[DataMember(Name = nameof(WeeklyFreeUses), IsRequired = true), SerializeField]
		private int weeklyFreeUses = default;

		public Currency Price => price;
		public int InitialFreeUses => initialFreeUses;
		public int WeeklyFreeUses => weeklyFreeUses;
	}
}
