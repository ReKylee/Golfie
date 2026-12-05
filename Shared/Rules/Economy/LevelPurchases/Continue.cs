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
	[CreateAssetMenu(menuName = "Golfie/Gameplay/Continue")]
#endif
	public sealed class Continue : Item
	{
		[LabelText("Moves per Continue"), Tooltip("Moves added by each Continue in the current attempt.")]
		[DataMember(Name = nameof(ExtraMoves), IsRequired = true), SerializeField]
		[MinValue(1)] private int extraMoves = default;

		[LabelText("Diamonds per Continue"), Tooltip("Each row allows one Continue per attempt. Prices apply in order.")]
		[SerializeField]
#if UNITY_EDITOR
		[ListDrawerSettings(DefaultExpandedState = true, CustomAddFunction = nameof(NextPrice))]
#endif
		[RequiredListLength(1, int.MaxValue)]
		[FixedCurrency(CurrencyType.Diamonds, 1)]
		[ValidateInput(nameof(ValidPrices), "Continue prices must be positive Diamond amounts and increase with each use.")]
		[DataMember(IsRequired = true)]
		private Currency[] prices = Array.Empty<Currency>();

		public int ExtraMoves => extraMoves;
		public int Count => prices?.Length ?? 0;
		public Currency Price(int index) => prices[index];

#if UNITY_EDITOR
		private Currency NextPrice() => Currency.Diamonds(Count == 0 ? 1 :
			(int)Math.Min((long)Price(Count - 1).Amount + 1, int.MaxValue));
#endif

		internal bool ValidPrices()
		{
			for (int i = 0; i < Count; i++)
				if (!prices[i].Is(CurrencyType.Diamonds, 1) || (i > 0 && prices[i] <= prices[i - 1]))
					return false;
			return Count > 0;
		}

	}
}
