using _Project.Scripts.Services;
using Golfie.Economy;
using Golfie.Save;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;

namespace _Project.Scripts.Meta.DailyReward
{
	public sealed class DailyReward : MonoBehaviour
	{
		[SerializeField] [Required] private TMP_Text dailyRewardLabel;

		private void OnEnable()
		{
			var gifts = ServiceProvider.Config.Economy.DailyGifts;
			int day = ServiceProvider.Save.Load(SaveKeys.GiftDay);
			if (day < 1 || day > gifts.Length)
			{
				dailyRewardLabel.text = "Play daily to collect all seven gifts";
				return;
			}
			Gift gift = gifts[day - 1];
			string coins = gift.Coins == 1 ? "coin" : "coins";
			string diamonds = gift.Diamonds == 1 ? "diamond" : "diamonds";
			string amount = gift switch
			{
				{ Coins: 0 }    => $"+{gift.Diamonds} {diamonds}",
				{ Diamonds: 0 } => $"+{gift.Coins} {coins}",
				_               => $"+{gift.Coins} {coins}, +{gift.Diamonds} {diamonds}"
			};
			string next = day == gifts.Length ? "A new week starts tomorrow" : "Come back tomorrow";
			dailyRewardLabel.text = $"Collected  {amount}\n<size=72%>{next}</size>";
		}
	}
}
