using System;
using Golfie.Advertisements;
using Golfie.Services;
using UnityEngine;

namespace Golfie.UI
{
    /// <summary>
    /// A group of menu panels. A child may show its own banner while the rest block ads.
    /// </summary>
    public sealed class PopupLayer : MonoBehaviour
    {
        [SerializeField] private Popup bannerPanel;
        private Popup[] _panels;
        private IAdBanners _ads;
        private int _visible;
        public bool IsClear => _visible == 0;
        public event Action Cleared;

        private void Awake()
        {
            _ads = ServiceProvider.Ads;
            _panels = GetComponentsInChildren<Popup>(true);
            foreach (var panel in _panels)
            {
                panel.VisibilityChanged += Count;
                if (panel != bannerPanel && _ads != null)
                    panel.VisibilityChanged += _ads.SetBlockingPopup;
            }
        }

        private void OnDestroy()
        {
            foreach (var panel in _panels)
            {
                panel.VisibilityChanged -= Count;
                if (panel != bannerPanel && _ads != null)
                    panel.VisibilityChanged -= _ads.SetBlockingPopup;
            }
        }

        private void Count(bool shown)
        {
            _visible += shown ? 1 : -1;
            if (shown && _visible == 1) Canvas.preWillRenderCanvases -= NotifyClear;
            else if (_visible == 0 && isActiveAndEnabled) Canvas.preWillRenderCanvases += NotifyClear;
        }

        // Let the closing panel finish deactivating before another panel can open.
        private void NotifyClear()
        {
            Canvas.preWillRenderCanvases -= NotifyClear;
            Cleared?.Invoke();
        }

        private void OnDisable() => Canvas.preWillRenderCanvases -= NotifyClear;
    }
}
