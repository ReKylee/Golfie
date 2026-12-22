using System;
using UnityEngine;

namespace Golfie.Gameplay
{
    /// <summary>
    /// Shows whether a <see cref="PortalPair"/> is on. The coloured panes in both doorways are drawn while it is on, and
    /// the frames stand empty while it is off.
    /// </summary>
    [RequireComponent(typeof(PortalPair))]
    public sealed class PortalPanes : MonoBehaviour
    {
        [Tooltip("The front and back pane of both doorways.")]
        [SerializeField] private Renderer[] panes = Array.Empty<Renderer>();

        private PortalPair _pair;

        private void Awake()
        {
            _pair = GetComponent<PortalPair>();
        }

        // shortcut: the panes check the pair every frame. Have the pair show them when it switches once portals are rebuilt.
        private void LateUpdate()
        {
            foreach (Renderer pane in panes)
            {
                pane.enabled = _pair.IsOn;
            }
        }
    }
}
