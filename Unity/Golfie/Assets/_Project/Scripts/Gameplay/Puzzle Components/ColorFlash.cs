using LitMotion;
using LitMotion.Extensions;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Flashes a renderer to a colour and fades it back to its material's own Base Color. An event such as a Button's
    /// Pressed list calls <see cref="Play"/>. The fade runs on the renderer's own copy of its material, so other objects
    /// that share the material don't flash.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public sealed class ColorFlash : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("Colour at the start of the flash. It fades back to the material's Base Color, which must be darker to show it.")]
        [SerializeField] private Color flash = Color.white;

        [Tooltip("Seconds the flash takes to fade.")]
        [SerializeField, Min(0.01f)] private float duration = 0.4f;

        private Material _material;
        private Color _rest;
        private MotionHandle _fade;

        // Renderer.material makes this renderer's own copy of its material, which this object then owns and destroys.
        private void Awake()
        {
            _material = GetComponent<Renderer>().material;
            _rest = _material.GetColor(BaseColor);
        }

        private void OnDisable() => _fade.TryComplete();

        private void OnDestroy() => Destroy(_material);

        public void Play()
        {
            _fade.TryComplete();
            _fade = LMotion.Create(flash, _rest, duration).BindToMaterialColor(_material, BaseColor);
        }
    }
}
