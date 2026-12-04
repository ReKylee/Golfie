using Golfie.Economy;
using LitMotion;
using LitMotion.Extensions;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;

namespace Golfie.UI.Rewards
{
	public sealed class DailyRewardTile : MonoBehaviour
	{
		[SerializeField, Required] private TMP_Text heading;
		[SerializeField, Required] private TMP_Text amount;
		[SerializeField, Required] private RectTransform coin;
		[SerializeField, Required] private RectTransform diamond;
		[SerializeField, Required] private GameObject today;
		[SerializeField, Required] private GameObject collected;
		[SerializeField, Required] private GameObject laurels;
		[SerializeField] private Color ink = new Color32(20, 50, 31, 255);
		[SerializeField] private Color highlight = new Color32(255, 238, 188, 255);

		internal void Bind(Gift gift, int day, bool final)
		{
			laurels.SetActive(final);
			name = $"Day {day}";
			heading.text = $"DAY {day}";

			bool both = gift.Coins > 0 && gift.Diamonds > 0;
			coin.gameObject.SetActive(gift.Coins > 0);
			diamond.gameObject.SetActive(gift.Diamonds > 0);
			coin.anchoredPosition = new Vector2(both ? -51 : 0, coin.anchoredPosition.y);
			diamond.anchoredPosition = new Vector2(both ? 51 : 0, diamond.anchoredPosition.y);
			amount.text = both ? $"{gift.Coins} + {gift.Diamonds}" : (gift.Coins + gift.Diamonds).ToString();
		}

		internal void ShowProgress(int day, int claimedDay)
		{
			bool current = day == claimedDay;
			heading.color = amount.color = current ? highlight : ink;
			today.SetActive(current);
			collected.SetActive(day <= claimedDay);
			transform.localScale = collected.transform.localScale = Vector3.one;
		}

		internal void Animate(MotionSequenceBuilder entrance, float start, float stampTime)
		{
			entrance.Insert(start, LMotion.Create(Vector2.zero, Vector2.one, 0.34f)
				.WithEase(Ease.OutBack).BindToLocalScaleXY(transform));

			if (today.activeSelf)
				entrance.Insert(stampTime, LMotion.Create(Vector2.zero, Vector2.one, 0.3f)
					.WithEase(Ease.OutBack).BindToLocalScaleXY(collected.transform));
		}
	}
}
