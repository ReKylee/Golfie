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
		[SerializeField, MinValue(1)] private int version = 1;

		// Provisional until each course is authored and checked against its level prefab.
		[SerializeField] private bool coursesVerified = false;
		[SerializeField, TableList] private CourseRules[] courses = CourseRules.CreateDefaults();

		public int Version => version;
		public bool CoursesVerified => coursesVerified;
		public ReadOnlySpan<CourseRules> Courses => courses;

		[Header("Rewards")]
		[SerializeField] private WinRewards winRewards = WinRewards.CreateDefault();
		[SerializeField, TableList, RequiredListLength(7)] private Gift[] dailyGifts = Gift.CreateDefaults();

		public WinRewards WinRewards => winRewards;
		public ReadOnlySpan<Gift> DailyGifts => dailyGifts;

		[Header("Level purchases")]
		[SerializeField] private BoosterOffer undo = BoosterOffer.CreateDefault(Booster.Undo);
		[SerializeField] private BoosterOffer holeMagnet = BoosterOffer.CreateDefault(Booster.HoleMagnet);
		[SerializeField] private ContinueOffer continues = ContinueOffer.CreateDefault();

		public BoosterOffer Undo => undo;
		public BoosterOffer HoleMagnet => holeMagnet;
		public ContinueOffer Continues => continues;

		[Header("Progression")]
		[SerializeField] private Progression progression = Progression.CreateDefault();
		public Progression Progression => progression;

		[SerializeField] private ClubUpgrades club = ClubUpgrades.CreateDefault();
		public ClubUpgrades Club => club;

		[Header("Monetization")]
		[SerializeField] private ShopCatalog shop = ShopCatalog.CreateDefault();
		[SerializeField] private AdPolicy ads = AdPolicy.CreateDefault();

		public ShopCatalog Shop => shop;
		public AdPolicy Ads => ads;
	}
}
