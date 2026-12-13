using Golfie.Advertisements;
using Golfie.Services;
using LitMotion;
using LitMotion.Extensions;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    ///     A popup that drops onto the screen like a card tossed on the table. Wire Open and Close to buttons;
    ///     the backdrop behind the panel is a button that closes it.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
	public sealed class Popup : MonoBehaviour
	{
		[SerializeField] [Required] private RectTransform panel;
		[SerializeField] private Vector2 visualOverflow = new(120f, 200f);
		[SerializeField] private bool blocksBanners = true;

		private IAdBanners _ads;

		private CanvasGroup _group;
		private MotionHandle _motion;

		private void Awake() => _group = GetComponent<CanvasGroup>();

		private void OnEnable()
		{
			if (!blocksBanners) return;
			_ads = ServiceProvider.Ads;
			_ads?.SetBlockingPopup(true);
		}

		private void OnDisable()
		{
			_motion.TryCancel();
			_ads?.SetBlockingPopup(false);
			_ads = null;
		}

		public void Open()
		{
			gameObject.SetActive(true);
			transform.SetAsLastSibling();
			_group.interactable = true;
			_group.blocksRaycasts = true;

			// Account for authored controls that extend beyond the panel.
			Vector2 available = ((RectTransform)transform).rect.size;
			Vector2 target = Vector2.one * Mathf.Min(1f, Mathf.Min(
				available.x / (panel.rect.width + visualOverflow.x),
				available.y / (panel.rect.height + visualOverflow.y)));
			Vector2 start = _motion.IsPlaying() ? (Vector2)panel.localScale : target * 0.7f;
			_motion.TryCancel();
			_motion = LSequence.Create()
							   .Append(LMotion.Create(_group.alpha, 1f, 0.18f).BindToAlpha(_group))
							   .Join(LMotion.Create(start, target, 0.5f).WithEase(Ease.OutBack)
											.BindToLocalScaleXY(panel))
							   .Join(LMotion.Create(-6f, 0f, 0.6f).WithEase(Ease.OutElastic)
											.BindToLocalEulerAnglesZ(panel))
							   .Run();
		}

		public void Close()
		{
			if (!isActiveAndEnabled || !_group.interactable)
				return;
			_group.interactable = false;
			_group.blocksRaycasts = false;

			_motion.TryCancel();
			_motion = LSequence.Create()
							   .Append(LMotion.Create((Vector2)panel.localScale, (Vector2)panel.localScale * 0.8f, 0.18f)
											  .WithEase(Ease.InBack).BindToLocalScaleXY(panel))
							   .Join(LMotion.Create(_group.alpha, 0f, 0.18f).BindToAlpha(_group))
							   .Run(builder => builder.WithOnComplete(() => gameObject.SetActive(false)));
		}
	}
}
