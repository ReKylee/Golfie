using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Shows whether a <see cref="PuzzleButton"/>'s targets are on. Its icon glows while they are and goes dim while they
    /// are not.
    /// </summary>
    [RequireComponent(typeof(PuzzleButton))]
    public sealed class ButtonLight : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] private Renderer icon;

        [Tooltip("Colour of the icon while the Button's targets are on.")]
        [SerializeField, ColorUsage(true, true)] private Color lit = Color.white;

        [Tooltip("Colour of the icon while the Button's targets are off.")]
        [SerializeField] private Color dim = new Color(0f, 0f, 0f, 0.35f);

        private PuzzleButton _button;
        private MaterialPropertyBlock _color;

        private void Awake()
        {
            _button = GetComponent<PuzzleButton>();
            _color = new MaterialPropertyBlock();
        }

        // A property block changes the colour on this icon alone and leaves the shared material as it is.
        private void LateUpdate()
        {
            _color.SetColor(BaseColor, _button.IsLit ? lit : dim);
            icon.SetPropertyBlock(_color);
        }
    }
}
