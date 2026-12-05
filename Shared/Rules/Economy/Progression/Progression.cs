using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct Progression
	{
		[Title("XP per level")]
		[LabelText("XP for level 2"), Tooltip("XP needed to advance from player level 1 to 2.")]
		[MinValue(1)] public int InitialRequirement;
		[LabelText("Increase per level"), Tooltip("XP added to the requirement each level until it reaches the cap.")]
		[MinValue(1)] public int Growth;
		[LabelText("Max XP per level"), Tooltip("Maximum XP needed for a single level. Players keep leveling up at this rate.")]
		[MinValue(nameof(InitialRequirement))] public int MaximumRequirement;

		[Tooltip("Titles unlock in order at levels 1, 2, 4, 7, 11 and so on.")]
		[SerializeField, LabelText("Rank unlocks")]
#if UNITY_EDITOR
		[TableList(AlwaysExpanded = true, CellPadding = 3, DrawScrollView = false)]
#endif
		[RequiredListLength(1, int.MaxValue)]
		private Rank[] titles;

		public Progression(int initialRequirement, int growth, int maximumRequirement, Rank[] titles)
		{
			InitialRequirement = initialRequirement;
			Growth = growth;
			MaximumRequirement = maximumRequirement;
			this.titles = titles;
		}

		internal readonly ReadOnlySpan<Rank> Titles => titles;

		public readonly Rank Evaluate(long totalXp)
		{
			if (totalXp < 0)
				throw new ArgumentOutOfRangeException(nameof(totalXp));

			long stepsToCap = ((long)MaximumRequirement - InitialRequirement + Growth - 1) / Growth;
			long cappedXp = totalXp - CostOf(stepsToCap);
			if (cappedXp >= 0)
				return RankAt(checked(1 + stepsToCap + cappedXp / MaximumRequirement),
							  (int)(cappedXp % MaximumRequirement), MaximumRequirement);

			// Invert the arithmetic sum. Use the exact cost to settle either side of a promotion.
			double b = InitialRequirement - Growth / 2.0;
			long steps = (long)Math.Round((Math.Sqrt(b * b + 2.0 * Growth * totalXp) - b) / Growth);
			if (CostOf(steps) > totalXp)
				--steps;

			return RankAt(1 + steps, (int)(totalXp - CostOf(steps)), (int)(InitialRequirement + Growth * steps));
		}

		private readonly long CostOf(long steps) =>
			InitialRequirement * steps + steps * (steps - 1) / 2 * Growth;

		private readonly Rank RankAt(long level, int into, int next)
		{
			// Title i unlocks at level 1 + i(i + 1)/2. Clamp before narrowing the uncapped level.
			double index = (Math.Sqrt(1 + 8.0 * (level - 1)) - 1) / 2;
			Rank rank = titles[(int)Math.Min(index, titles.Length - 1)];
			rank.Level = level;
			rank.XpIntoLevel = into;
			rank.XpForNextLevel = next;
			return rank;
		}
	}
}
