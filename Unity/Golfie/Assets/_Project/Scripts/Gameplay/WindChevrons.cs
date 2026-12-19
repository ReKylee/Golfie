using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Shows which way a <see cref="WindField"/> pushes. Flat arrow particles float low over the ground from the field's
    /// upwind face and cross it once. They fly while the field is on, and when it switches off the arrows already in the
    /// air finish crossing.
    /// </summary>
    [RequireComponent(typeof(WindField), typeof(ParticleSystem))]
    public sealed class WindChevrons : MonoBehaviour
    {
        // Keeps the lowest arrows off the ground so it does not flicker through them.
        private const float GroundLift = 0.02f;

        [Tooltip("Highest the arrows float above the bottom of the field, in metres. Low arrows stay readable from the low camera.")]
        [SerializeField, Min(0f)] private float floatHeight = 0.4f;

        private WindField _field;
        private ParticleSystem _arrows;

        // Fits the emitter to the upwind face of the field's box, in a band from just above its bottom up to floatHeight.
        // The arrows fly at the Particle System's Start Speed, which must be above 0.
        private void Awake()
        {
            _field = GetComponent<WindField>();
            _arrows = GetComponent<ParticleSystem>();
            BoxCollider box = GetComponent<BoxCollider>();
            float band = Mathf.Min(floatHeight, box.size.y) - GroundLift;
            ParticleSystem.ShapeModule shape = _arrows.shape;
            shape.position = new Vector3(box.center.x, box.center.y - box.size.y / 2f + GroundLift + band / 2f,
                box.center.z - box.size.z / 2f);
            shape.scale = new Vector3(box.size.x, band, 0f);
            ParticleSystem.MainModule main = _arrows.main;
            main.startLifetime = box.size.z / main.startSpeed.constant;
        }

        // A Button switches the field by its enabled checkbox, so the arrows follow it a frame at most behind.
        private void LateUpdate()
        {
            if (_field.enabled == _arrows.isEmitting)
            {
                return;
            }

            if (_field.enabled)
            {
                _arrows.Play();
            }
            else
            {
                _arrows.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}
