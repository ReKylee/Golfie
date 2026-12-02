using LitMotion;
using LitMotion.Extensions;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    /// A popup that drops onto the screen like a card tossed on the table. Wire Open and Close to buttons;
    /// the backdrop behind the panel is a button that closes it.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class Popup : MonoBehaviour
    {
        [SerializeField] private RectTransform panel;

        private CanvasGroup _group;
        private MotionHandle _fade, _scale, _tilt;

        private void Awake() => _group = GetComponent<CanvasGroup>();

        public void Open()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            _group.interactable = true;
            _group.blocksRaycasts = true;

            Cancel();
            _fade = LMotion.Create(_group.alpha, 1f, 0.18f).BindToAlpha(_group).AddTo(this);
            _scale = LMotion.Create(Vector2.one * 0.7f, Vector2.one, 0.5f).WithEase(Ease.OutBack).BindToLocalScaleXY(panel).AddTo(this);
            _tilt = LMotion.Create(-6f, 0f, 0.6f).WithEase(Ease.OutElastic).BindToLocalEulerAnglesZ(panel).AddTo(this);
        }

        public void Close()
        {
            if (!_group.interactable)
                return;
            _group.interactable = false;
            _group.blocksRaycasts = false;

            Cancel();
            _scale = LMotion.Create((Vector2)panel.localScale, Vector2.one * 0.8f, 0.18f).WithEase(Ease.InBack).BindToLocalScaleXY(panel).AddTo(this);
            _fade = LMotion.Create(_group.alpha, 0f, 0.18f)
                .WithOnComplete(() => gameObject.SetActive(false))
                .BindToAlpha(_group)
                .AddTo(this);
        }

        private void Cancel()
        {
            _fade.TryCancel();
            _scale.TryCancel();
            _tilt.TryCancel();
        }
    }
}
