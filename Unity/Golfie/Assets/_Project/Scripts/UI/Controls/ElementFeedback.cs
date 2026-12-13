using LitMotion;
using LitMotion.Extensions;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    /// Accents a UI element and settles it back at its authored scale or rotation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ElementFeedback : MonoBehaviour
    {
        private enum Effect { Punch, Turn }

        [SerializeField] private Effect effect;
        [SerializeField, Tooltip("Scale fraction for a punch or starting angle in degrees for a turn.")]
        private float strength = 0.18f;
        [SerializeField, Min(0)] private float duration = 0.46f;
        private MotionHandle _motion;

        public void Play()
        {
            Finish();
            var target = transform;
            if (effect == Effect.Punch)
            {
                Vector3 scale = target.localScale;
                _motion = LMotion.Punch.Create(scale, scale * strength, duration).BindToLocalScale(target);
            }
            else
            {
                float angle = target.localEulerAngles.z;
                _motion = LMotion.Create(angle + strength, angle, duration)
                    .WithEase(Ease.OutBack).BindToLocalEulerAnglesZ(target);
            }
        }

        public void Finish() => _motion.TryComplete();

        private void OnDisable() => Finish();
    }
}
