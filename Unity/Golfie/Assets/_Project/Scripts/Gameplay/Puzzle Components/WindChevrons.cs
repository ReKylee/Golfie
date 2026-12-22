using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Fits a <see cref="WindField"/>'s arrows to its box. Flat arrow particles float low over the ground from the field's
    /// upwind face and cross it once. The field starts and stops them.
    /// </summary>
    [RequireComponent(typeof(WindField), typeof(ParticleSystem))]
    public sealed class WindChevrons : MonoBehaviour
    {
        // Keeps the lowest arrows off the ground so it does not flicker through them.
        private const float GroundLift = 0.02f;

        [Tooltip("Highest the arrows float above the bottom of the field, in metres. Low arrows stay readable from the low camera.")]
        [SerializeField, Min(0f)] private float floatHeight = 0.4f;

        // Fits the emitter to the upwind face of the field's box, in a band from just above its bottom up to floatHeight.
        // The arrows fly at the Particle System's Start Speed, which must be above 0.
        private void Awake()
        {
            var arrows = GetComponent<ParticleSystem>();
            BoxCollider box = GetComponent<BoxCollider>();
            float band = Mathf.Min(floatHeight, box.size.y) - GroundLift;
            ParticleSystem.ShapeModule shape = arrows.shape;
            shape.position = new Vector3(box.center.x, box.center.y - box.size.y / 2f + GroundLift + band / 2f,
                box.center.z - box.size.z / 2f);
            shape.scale = new Vector3(box.size.x, band, 0f);
            ParticleSystem.MainModule main = arrows.main;
            main.startLifetime = box.size.z / main.startSpeed.constant;
        }
    }
}
