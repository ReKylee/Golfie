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
		[ValidateInput(nameof(HasTitle), "Enter a rank title.")]
		public string Title;
		internal readonly bool HasTitle => !string.IsNullOrWhiteSpace(Title);
		public Color BadgeColor;
		[field: NonSerialized] public long Level { get; internal set; }
		[field: NonSerialized] public int XpIntoLevel { get; internal set; }
		[field: NonSerialized] public int XpForNextLevel { get; internal set; }

		public Rank(string title, Color badgeColor) : this()
		{
			Title = title ?? throw new ArgumentNullException(nameof(title));
			BadgeColor = badgeColor;
		}
	}
}
