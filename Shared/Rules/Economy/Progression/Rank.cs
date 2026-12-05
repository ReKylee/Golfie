using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	[Serializable]
	public struct Rank
	{
#if UNITY_EDITOR
		[DelayedProperty]
#endif
		[Tooltip("Player-facing name from this unlock until the next rank.")]
		[ValidateInput(nameof(HasTitle), "Enter a rank title.")]
		public string Title;
		internal readonly bool HasTitle => !string.IsNullOrWhiteSpace(Title);
#if !GOLFIE_CLOUD
		[TableColumnWidth(86, false), Tooltip("Color of this rank's badge.")]
		public Color BadgeColor;
#endif
		[field: NonSerialized] public long Level { get; internal set; }
		[field: NonSerialized] public int XpIntoLevel { get; internal set; }
		[field: NonSerialized] public int XpForNextLevel { get; internal set; }

#if !GOLFIE_CLOUD
		public Rank(string title, Color badgeColor) : this()
		{
			Title = title ?? throw new ArgumentNullException(nameof(title));
			BadgeColor = badgeColor;
		}
#endif
	}
}
