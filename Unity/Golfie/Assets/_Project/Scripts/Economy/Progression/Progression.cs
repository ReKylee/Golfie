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
		[MinValue(1)] public int InitialRequirement;
		[MinValue(1)] public int Growth;
		[MinValue(nameof(InitialRequirement))] public int MaximumRequirement;

		[Tooltip("Titles unlock in order at levels 1, 2, 4, 7, 11 and so on.")]
		[SerializeField]
		[TableList]
		[RequiredListLength(1, int.MaxValue)]
		private Rank[] titles;

		public Progression(int initialRequirement, int growth, int maximumRequirement, Rank[] titles)
		{
			InitialRequirement = initialRequirement;
			Growth = growth;
			MaximumRequirement = maximumRequirement;
			this.titles = titles;
		}

		internal static Progression CreateDefault() => new(100, 50, 800, new Rank[]
		{
			new("Caddie", new Color(168 / 255f, 112 / 255f, 63 / 255f)),
			new("Junior Member", new Color(154 / 255f, 163 / 255f, 171 / 255f)),
			new("Member", new Color(212 / 255f, 169 / 255f, 62 / 255f)),
			new("Senior Member", new Color(62 / 255f, 127 / 255f, 90 / 255f)),
			new("Club Captain", new Color(47 / 255f, 79 / 255f, 143 / 255f)),
			new("Club Champion", new Color(142 / 255f, 44 / 255f, 58 / 255f)),
			new("Tour Pro", new Color(0.03f, 0.45f, 0.48f)),
			new("Tour Champion", new Color(0.43f, 0.24f, 0.67f)),
			new("Major Winner", new Color(0.76f, 0.27f, 0.08f)),
			new("Golf Legend", new Color(0.15f, 0.17f, 0.28f))
		});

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
