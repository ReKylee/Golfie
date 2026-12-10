using System;
using System.Collections.Generic;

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

    public sealed class ProgressionRules
    {
        // Bounds the per-version direct lookup before allocating from remote configuration.
        public const int MaximumRankLevel = 10_000;

        private readonly long _initial;
        private readonly long _growth;
        private readonly long _maximum;
        private readonly long _stepsToCap;
        private readonly long _costToCap;
        private readonly int[] _ranksByLevel;
        private readonly RankDefinition[] _ranks;

        public ProgressionRules(ProgressionDefinition definition)
        {
            if (definition == null || definition.InitialRequirement < 1 || definition.Growth < 1 ||
                definition.MaximumRequirement < definition.InitialRequirement)
                throw new ArgumentException("A valid XP curve is required.", nameof(definition));
            if (definition.Ranks == null || definition.Ranks.Length == 0 ||
                definition.Ranks.Length > MaximumRankLevel)
                throw new ArgumentException("Assign ordered ranks.", nameof(definition));

            var ids = new HashSet<string>(StringComparer.Ordinal);
            int previousLevel = 0;
            foreach (var rank in definition.Ranks)
            {
                if (string.IsNullOrWhiteSpace(rank.Id) || rank.Id.Length > 64 ||
                    string.IsNullOrWhiteSpace(rank.Title) || rank.Title.Length > 128 ||
                    !ValidColor(rank.BadgeColor) ||
                    !ids.Add(rank.Id) || rank.MinimumLevel <= previousLevel ||
                    rank.MinimumLevel > MaximumRankLevel)
                    throw new ArgumentException("Ranks need unique IDs, titles, finite RGBA channels in [0,1] and increasing levels within the supported limit.", nameof(definition));
                previousLevel = rank.MinimumLevel;
            }
            if (definition.Ranks[0].MinimumLevel != 1)
                throw new ArgumentException("The first rank must start at level 1.", nameof(definition));

            _initial = definition.InitialRequirement;
            _growth = definition.Growth;
            _maximum = definition.MaximumRequirement;
            _stepsToCap = (_maximum - _initial + _growth - 1) / _growth;
            _costToCap = CostOf(_stepsToCap);

            // Assigned definitions are immutable for this index lifetime; rebuild after an authoring change.
            _ranks = definition.Ranks;
            _ranksByLevel = new int[previousLevel + 1];
            for (int index = 0; index < definition.Ranks.Length; index++)
            {
                var rank = definition.Ranks[index];
                int end = index + 1 < definition.Ranks.Length
                    ? definition.Ranks[index + 1].MinimumLevel : _ranksByLevel.Length;
                Array.Fill(_ranksByLevel, index, rank.MinimumLevel, end - rank.MinimumLevel);
            }
        }

        public AccountProgress Evaluate(long totalXp)
        {
            if (totalXp < 0) throw new ArgumentOutOfRangeException(nameof(totalXp));
            long cappedXp = totalXp - _costToCap;
            if (cappedXp >= 0)
                return At(checked(1 + _stepsToCap + cappedXp / _maximum),
                    (int)(cappedXp % _maximum), (int)_maximum);

            // Invert the arithmetic sum, then settle the exact side of a promotion.
            double b = _initial - _growth / 2.0;
            long steps = (long)Math.Round((Math.Sqrt(b * b + 2.0 * _growth * totalXp) - b) / _growth);
            if (CostOf(steps) > totalXp) --steps;
            return At(1 + steps, (int)(totalXp - CostOf(steps)), (int)(_initial + _growth * steps));
        }

        private static bool ValidColor(RgbaColor color) =>
            color.R >= 0 && color.R <= 1 && color.G >= 0 && color.G <= 1 &&
            color.B >= 0 && color.B <= 1 && color.A >= 0 && color.A <= 1;

        private long CostOf(long steps) =>
            _initial * steps + steps * (steps - 1) / 2 * _growth;

        private AccountProgress At(long level, int into, int next) =>
            new AccountProgress(level, into, next, _ranks[_ranksByLevel[(int)Math.Min(level, _ranksByLevel.Length - 1)]]);
    }
}