using _Project.Scripts.Services;
using Golfie.Save;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;

namespace _Project.Scripts.Meta.DailyReward
{
	public sealed class RewardDay : MonoBehaviour
	{
		[SerializeField, Range(1, 7)] private int day = 1;
		[SerializeField, Required] private TMP_Text heading;
		[SerializeField, Required] private TMP_Text amount;
		[SerializeField, Required] private RectTransform coin;
		[SerializeField, Required] private RectTransform diamond;
		[SerializeField, Required] private GameObject today;
		[SerializeField, Required] private GameObject collected;
		[SerializeField] private Color ink = new Color32(20, 50, 31, 255);
		[SerializeField] private Color highlight = new Color32(255, 238, 188, 255);

		private void OnEnable()
		{
			int streak = ServiceProvider.Save.Load(SaveKeys.GiftDay);
			var gift = ServiceProvider.Config.Economy.DailyGifts[day - 1];
			bool current = day == streak;
			heading.text = $"DAY {day}";
			heading.color = amount.color = current ? highlight : ink;
			today.SetActive(current);
			collected.SetActive(day <= streak);

			bool both = gift.Coins > 0 && gift.Diamonds > 0;
			coin.gameObject.SetActive(gift.Coins > 0);
			diamond.gameObject.SetActive(gift.Diamonds > 0);
			coin.anchoredPosition = new Vector2(both ? -51 : 0, coin.anchoredPosition.y);
			diamond.anchoredPosition = new Vector2(both ? 51 : 0, diamond.anchoredPosition.y);
			amount.text = both ? $"{gift.Coins} + {gift.Diamonds}" : (gift.Coins + gift.Diamonds).ToString();
		}
	}
}
