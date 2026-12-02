using System;
using UnityEngine;

namespace Golfie.Meta
{
    /// <summary>The club ranks and the total XP at which each one starts.</summary>
    [CreateAssetMenu(menuName = "Golfie/Rank Table")]
    public sealed class RankTable : ScriptableObject
    {
        [Serializable]
        public struct Rank
        {
            public string name;
            [Tooltip("Total XP at which this rank starts.")]
            [Min(0)] public int xp;
            public Color badgeColor;
        }

        public readonly struct Standing
        {
            public readonly int Index;
            public readonly Rank Rank;
            public readonly int XpIntoRank;
            /// <summary>XP from the start of this rank to the next one, or 0 at the top rank.</summary>
            public readonly int XpForNextRank;

            public Standing(int index, Rank rank, int xpIntoRank, int xpForNextRank)
            {
                Index = index;
                Rank = rank;
                XpIntoRank = xpIntoRank;
                XpForNextRank = xpForNextRank;
            }

            public bool IsTopRank => XpForNextRank == 0;
            public float Progress => IsTopRank ? 1f : (float)XpIntoRank / XpForNextRank;
        }

        [Tooltip("In ascending XP order, starting at 0 XP.")]
        [SerializeField] private Rank[] ranks = Array.Empty<Rank>();

        public Standing Evaluate(int xp)
        {
            if (ranks.Length == 0)
                throw new InvalidOperationException($"Rank table '{name}' has no ranks.");

            xp = Mathf.Max(xp, ranks[0].xp);
            int index = 0;
            while (index + 1 < ranks.Length && xp >= ranks[index + 1].xp)
                index++;

            int next = index + 1 < ranks.Length ? ranks[index + 1].xp - ranks[index].xp : 0;
            return new Standing(index, ranks[index], xp - ranks[index].xp, next);
        }

        private void OnValidate()
        {
            for (int i = 1; i < ranks.Length; i++)
                if (ranks[i].xp <= ranks[i - 1].xp)
                    Debug.LogWarning($"Rank table '{name}': '{ranks[i].name}' must need more XP than '{ranks[i - 1].name}'.", this);
        }
    }
}
