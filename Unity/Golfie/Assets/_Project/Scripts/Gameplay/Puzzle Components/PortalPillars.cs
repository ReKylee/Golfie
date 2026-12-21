using System;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Gives both frames of a <see cref="PortalPair"/> the same colour, so the player sees which two doorways belong
    /// together. Each pair in a level gets a colour of its own in the Inspector, and they all share one material.
    /// </summary>
    [RequireComponent(typeof(PortalPair))]
    public sealed class PortalPillars : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("Colour of both frames. Pick a different one for each pair in a level.")]
        [SerializeField] private Color color = new Color(0.55f, 0.35f, 0.9f);

        [Tooltip("The frames of both doorways.")]
        [SerializeField] private Renderer[] frames = Array.Empty<Renderer>();

        private void Awake()
        {
            Paint();
        }

        // Unity calls this in the Editor when a value changes and when the object loads, so the Scene view shows the colour.
        private void OnValidate()
        {
            Paint();
        }

        // A property block changes the colour on these renderers alone and leaves the shared material as it is.
        private void Paint()
        {
            var block = new MaterialPropertyBlock();
            block.SetColor(BaseColor, color);
            foreach (Renderer frame in frames)
            {
                // A slot in the list is empty until the level's author fills it.
                if (frame != null)
                {
                    frame.SetPropertyBlock(block);
                }
            }
        }
    }
}
