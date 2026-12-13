using System;

namespace Golfie.Contracts
{
    public readonly struct AccountProgress
    {
        public long Level { get; }
        public int XpIntoLevel { get; }
        public int XpForNextLevel { get; }
        public RankDefinition Rank { get; }

        internal AccountProgress(long level, int xpIntoLevel, int xpForNextLevel, RankDefinition rank)
        {
            Level = level;
            XpIntoLevel = xpIntoLevel;
            XpForNextLevel = xpForNextLevel;
            Rank = rank;
        }
    }

    [Serializable]
    public sealed class ProgressionDefinition
    {
        public int InitialRequirement;
        public int Growth;
        public int MaximumRequirement;
        public RankDefinition[] Ranks = Array.Empty<RankDefinition>();

        /// <summary>
        /// Invert the rising XP cost once. After the cap each level costs the same amount.
        /// </summary>
        public AccountProgress Evaluate(long totalXp)
        {
            long growth = Growth;
            long risingLevels = (MaximumRequirement - InitialRequirement + growth - 1) / growth;
            long atCap = CostThrough(risingLevels);
            if (totalXp >= atCap)
            {
                long surplus = totalXp - atCap;
                long level = checked(1 + risingLevels + surplus / MaximumRequirement);
                return Progress(level, (int)(surplus % MaximumRequirement), MaximumRequirement);
            }

            // Rationalize the quadratic for shallow curves to avoid subtracting two close values.
            double linear = InitialRequirement - growth * 0.5;
            double root = Math.Sqrt(linear * linear + 2.0 * growth * totalXp);
            long steps = (long)Math.Round(linear > 0
                ? 2.0 * totalXp / (linear + root)
                : (root - linear) / growth);
            long spent = CostThrough(steps);
            if (spent > totalXp)
            {
                --steps;
                spent -= InitialRequirement + steps * growth;
            }
            return Progress(steps + 1, (int)(totalXp - spent), (int)(InitialRequirement + steps * growth));
        }

        private long CostThrough(long levels) =>
            levels * InitialRequirement + levels * (levels - 1) / 2 * Growth;

        private AccountProgress Progress(long level, int earned, int required)
        {
            int low = 0;
            int high = Ranks.Length;
            while (low + 1 < high)
            {
                int middle = (low + high) >> 1;
                if (Ranks[middle].MinimumLevel > level) high = middle;
                else low = middle;
            }
            return new AccountProgress(level, earned, required, Ranks[low]);
        }
    }
}
