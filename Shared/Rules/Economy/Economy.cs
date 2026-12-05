using System;
#if !GOLFIE_CLOUD
using Sirenix.OdinInspector;
using UnityEngine;
#endif

namespace Golfie.Economy
{
	/// <summary>
	/// Complete versioned definition shared by configuration providers and the transaction authority.
	/// </summary>
	[Serializable]
	public sealed class Economy
	{
		[LabelText("Rules version"), Tooltip("Use the same rules version on the client and server.")]
		[SerializeField, MinValue(1)] private int version = 2;

		public int Version => version;

#if UNITY_EDITOR
		[TabGroup("Tuning", "Wins", SdfIconType.Star, TabLayouting = TabLayouting.MultiRow), PropertyOrder(1)]
#endif
		[InlineProperty, HideLabel]
		[SerializeField] private WinRewards winRewards = default;

#if UNITY_EDITOR
		[TabGroup("Tuning", "Gifts", SdfIconType.Gift, TabLayouting = TabLayouting.MultiRow), PropertyOrder(2)]
		[TableList(AlwaysExpanded = true, CellPadding = 3, DrawScrollView = false)]
		[OnCollectionChanged(nameof(InitializeEmptyGifts))]
#endif
		[Tooltip("Resets at 00:00 UTC. A missed day or the last gift restarts the streak at day 1.")]
		[SerializeField, RequiredListLength(1, int.MaxValue)] private DailyGift[] dailyGifts = Array.Empty<DailyGift>();

		public WinRewards WinRewards => winRewards;
		public ReadOnlySpan<DailyGift> DailyGifts => dailyGifts;

#if UNITY_EDITOR
		private void InitializeEmptyGifts()
		{
			// Odin inserts default structs, which would tag both amounts as Coins.
			for (int i = 0; i < dailyGifts.Length; i++)
				if (dailyGifts[i].Coins == default && dailyGifts[i].Diamonds == default)
					dailyGifts[i] = new DailyGift(Currency.Coins(0));
		}
#endif

#if UNITY_EDITOR
		[TabGroup("Tuning", "Spend", SdfIconType.Lightning, TabLayouting = TabLayouting.MultiRow), PropertyOrder(5)]
		[AssetsOnly, InlineEditor(Expanded = true)]
#endif
		[SerializeField, Required, LabelText("Undo")]
		private Booster undo = null;
#if UNITY_EDITOR
		[TabGroup("Tuning", "Spend", SdfIconType.Lightning, TabLayouting = TabLayouting.MultiRow), PropertyOrder(6)]
		[AssetsOnly, InlineEditor(Expanded = true)]
#endif
		[SerializeField, Required, LabelText("Hole Magnet")]
		private Booster holeMagnet = null;
#if UNITY_EDITOR
		[TabGroup("Tuning", "Spend", SdfIconType.Lightning, TabLayouting = TabLayouting.MultiRow), PropertyOrder(7)]
		[AssetsOnly, InlineEditor(Expanded = true)]
#endif
		[SerializeField, Required, LabelText("Continue")]
		private Continue continues = null;

		public Booster Undo => undo;
		public Booster HoleMagnet => holeMagnet;
		public Continue Continues => continues;

		internal Booster BoosterFor(EconomyAction action) => action switch
		{
			EconomyAction.Undo => undo,
			EconomyAction.HoleMagnet => holeMagnet,
			_ => throw new ArgumentOutOfRangeException(nameof(action))
		};

#if UNITY_EDITOR
		[TabGroup("Tuning", "Ranks", SdfIconType.Trophy, TabLayouting = TabLayouting.MultiRow), PropertyOrder(3)]
#endif
		[InlineProperty, HideLabel]
		[SerializeField] private Progression progression = default;
		public Progression Progression => progression;

#if UNITY_EDITOR
		[TabGroup("Tuning", "Club", SdfIconType.Flag, TabLayouting = TabLayouting.MultiRow), PropertyOrder(4)]
		[AssetsOnly, InlineEditor(Expanded = true)]
#endif
		[SerializeField, Required, LabelText("Club upgrades")]
		private ClubUpgrades club = null;
		public ClubUpgrades Club => club;

#if UNITY_EDITOR
		[TabGroup("Tuning", "Shop", SdfIconType.Bag, TabLayouting = TabLayouting.MultiRow), PropertyOrder(8)]
#endif
		[SerializeField, InlineProperty, HideLabel] private Shop shop = new();
		public Shop Shop => shop;

#if UNITY_EDITOR
		[TabGroup("Tuning", "Ads", SdfIconType.PlayCircle, TabLayouting = TabLayouting.MultiRow), PropertyOrder(9)]
#endif
		[InlineProperty, HideLabel]
		[SerializeField] private AdPolicy ads = default;
		public AdPolicy Ads => ads;
	}
}
