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

        [NonSerialized] private ushort[] _rankByLevel;

        private long RisingLevels => (MaximumRequirement - (long)InitialRequirement + Growth - 1) / Growth;

        /// <summary>
        /// Returns the lifetime XP at the start of a level. Costs form an arithmetic series up to the cap.
        /// </summary>
        public long XpAtLevel(int level)
        {
            long completed = level - 1L;
            long rising = Math.Min(completed, RisingLevels);
            return CostThrough(rising) + (completed - rising) * MaximumRequirement;
        }

        /// <summary>
        /// Builds the lookup once per immutable assignment. Editable drafts rebuild it after threshold edits.
        /// The final rank covers every higher level, so the index ends at its first level.
        /// </summary>
        public void RebuildRankIndex()
        {
            var index = new ushort[Ranks[^1].MinimumLevel];
            for (int i = 1; i < Ranks.Length; i++)
            {
                int first = Ranks[i].MinimumLevel - 1;
                int end = i + 1 == Ranks.Length ? index.Length : Ranks[i + 1].MinimumLevel - 1;
                Array.Fill(index, checked((ushort)i), first, end - first);
            }
            _rankByLevel = index;
        }

        /// <summary>
        /// Invert the rising XP cost once. After the cap each level costs the same amount.
        /// </summary>
        public AccountProgress Evaluate(long totalXp)
        {
            long growth = Growth;
            long risingLevels = RisingLevels;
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
            if (_rankByLevel == null) RebuildRankIndex();
            int index = _rankByLevel[(int)Math.Min(level, _rankByLevel.Length) - 1];
            return new AccountProgress(level, earned, required, Ranks[index]);
        }
    }
}
