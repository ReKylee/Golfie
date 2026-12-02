using LitMotion;
using LitMotion.Extensions;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    /// A hole on the level map. The flag lies on the green until the level is won, then stands in the hole
    /// and waves. The hole the player should play next bobs its number plate.
    /// </summary>
    public sealed class LevelNode : MonoBehaviour
    {
        [SerializeField] private RectTransform hole;
        [Tooltip("Pivot at the foot of the pole, in the hole.")]
        [SerializeField] private RectTransform flag;
        [SerializeField] private RectTransform pennant;
        [SerializeField] private RectTransform plate;
        [SerializeField] private float loweredAngle = -78f;

        private bool? _completed;
        private MotionHandle _raise, _wave, _bob;

        public RectTransform Hole => hole;

        public void Show(bool completed, bool next)
        {
            // Raise the flag with a flourish only when the level was won since the map last showed it.
            bool justWon = completed && _completed == false;
            _completed = completed;

            _raise.TryCancel();
            _wave.TryCancel();
            pennant.localScale = Vector3.one;
            if (justWon)
                _raise = LMotion.Create(loweredAngle, 0f, 0.8f).WithEase(Ease.OutBack).WithDelay(0.9f)
                    .BindToLocalEulerAnglesZ(flag).AddTo(this);
            else
                flag.localEulerAngles = new Vector3(0f, 0f, completed ? 0f : loweredAngle);
            if (completed)
                _wave = LMotion.Create(1f, 0.82f, 0.7f).WithEase(Ease.InOutSine).WithLoops(-1, LoopType.Yoyo)
                    .BindToLocalScaleX(pennant).AddTo(this);

            _bob.TryCancel();
            plate.localScale = Vector3.one;
            if (next)
                _bob = LMotion.Create(Vector2.one, Vector2.one * 1.12f, 0.55f).WithEase(Ease.InOutSine).WithLoops(-1, LoopType.Yoyo)
                    .BindToLocalScaleXY(plate).AddTo(this);
        }
    }
}
