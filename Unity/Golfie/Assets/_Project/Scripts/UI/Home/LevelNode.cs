using LitMotion;
using LitMotion.Extensions;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// A hole on the level map. The flag lies on the green until the level is won, then stands in the hole
    /// and waves. The hole the player should play next bobs its number plate.
    /// </summary>
    public sealed class LevelNode : MonoBehaviour
    {
        [SerializeField, Required] private Button button;
        [SerializeField, Required] private RectTransform hole;
        [Tooltip("Pivot at the foot of the pole, in the hole.")]
        [SerializeField, Required] private RectTransform flag;
        [SerializeField, Required] private RectTransform pennant;
        [SerializeField, Required] private RectTransform plate;
        [SerializeField] private float loweredAngle = -78f;

        private bool? _completed;
        // Infinite loops cannot be children of a finite sequence.
        private readonly CompositeMotionHandle _motions = new(3);

        public RectTransform Hole => hole;

        private void OnDisable() => _motions.Cancel();

        public void Show(bool completed, bool next, float revealDuration)
        {
            button.interactable = completed || next;
            // Raise the flag with a flourish only when the level was won since the map last showed it.
            bool justWon = completed && _completed == false;
            _completed = completed;

            _motions.Cancel();
            pennant.localScale = Vector3.one;
            if (justWon)
                _motions.Add(LMotion.Create(loweredAngle, 0f, 0.8f).WithEase(Ease.OutBack).WithDelay(revealDuration)
                    .BindToLocalEulerAnglesZ(flag));
            else
                flag.localEulerAngles = new Vector3(0f, 0f, completed ? 0f : loweredAngle);
            if (completed)
                _motions.Add(LMotion.Create(1f, 0.82f, 0.7f).WithEase(Ease.InOutSine).WithLoops(-1, LoopType.Yoyo)
                    .BindToLocalScaleX(pennant));

            plate.localScale = Vector3.one;
            if (next)
                _motions.Add(LMotion.Create(Vector2.one, Vector2.one * 1.12f, 0.55f).WithEase(Ease.InOutSine).WithLoops(-1, LoopType.Yoyo)
                    .BindToLocalScaleXY(plate));
        }
    }
}
