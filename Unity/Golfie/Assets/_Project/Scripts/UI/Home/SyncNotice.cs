using System;
using Golfie.Save;
using Golfie.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    internal sealed class SyncNotice
    {
        private readonly ISaveService _save;
        private readonly Image _panel;
        private readonly TMP_Text _message, _left, _right;
        private readonly Button _retry, _review;
        private string _reviewedConflict;
        private bool _busy;

        public SyncNotice(RectTransform parent, TMP_FontAsset font, ISaveService save)
        {
            _save = save;
            _panel = new GameObject("Account sync", typeof(Image)).GetComponent<Image>();
            var rect = _panel.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.right;
            rect.pivot = new Vector2(0.5f, 1);
            rect.sizeDelta = new Vector2(-60, 128);
            _panel.color = new Color32(24, 44, 59, 255);

            TMP_Text Label(Transform container, string name)
            {
                var text = new GameObject(name, typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
                text.rectTransform.SetParent(container, false);
                text.rectTransform.anchorMin = Vector2.zero;
                text.rectTransform.anchorMax = Vector2.one;
                text.rectTransform.sizeDelta = new Vector2(-16, -8);
                text.font = font;
                text.alignment = TextAlignmentOptions.Center;
                text.enableAutoSizing = true;
                text.fontSizeMin = 22;
                text.fontSizeMax = 34;
                text.raycastTarget = false;
                return text;
            }

            Button ActionButton(string name, float x, out TMP_Text label)
            {
                var image = new GameObject(name, typeof(Image), typeof(Button)).GetComponent<Image>();
                image.rectTransform.SetParent(rect, false);
                image.rectTransform.anchorMin = new Vector2(x, 0);
                image.rectTransform.anchorMax = new Vector2(x + 0.2f, 1);
                image.rectTransform.sizeDelta = new Vector2(-12, -16);
                image.color = new Color32(30, 98, 111, 255);
                label = Label(image.transform, "Label");
                return image.GetComponent<Button>();
            }

            _message = Label(rect, "Status");
            _review = ActionButton("Review", 0.6f, out _left);
            _retry = ActionButton("Retry", 0.8f, out _right);
            _review.onClick.AddListener(Review);
            _retry.onClick.AddListener(Retry);
        }

        private string Conflict => _save.CanDiscardPending ? _save.SyncMessage : null;

        public void Refresh()
        {
            if (!_panel) return;
            if (_reviewedConflict != Conflict) _reviewedConflict = null;
            bool confirm = _reviewedConflict != null;
            string message = ServiceProvider.Account?.RequiresSignIn == true
                ? "Restore your Unity Player Account in Settings to sync."
                : _save.SyncMessage;
            _panel.gameObject.SetActive(!string.IsNullOrEmpty(message));
            _message.rectTransform.anchorMax = new Vector2(_save.CanDiscardPending ? 0.6f : 0.8f, 1);
            _message.text = confirm ? "Discard the rejected batch? Your confirmed balance stays." : message;
            _review.gameObject.SetActive(_save.CanDiscardPending);
            _review.interactable = _retry.interactable = !_busy && !_save.IsSyncing;
            _left.text = confirm ? "Keep" : "Review";
            _right.text = confirm ? "Discard" : "Retry";
        }

        private void Review()
        {
            _reviewedConflict = _reviewedConflict == null ? Conflict : null;
            Refresh();
        }

        private async void Retry()
        {
            if (_busy || _save.IsSyncing) return;
            _busy = true;
            try
            {
                bool retryConflict = _save.NeedsReview && _reviewedConflict == null;
                if (_reviewedConflict != null && _reviewedConflict == Conflict)
                    await _save.DiscardPendingAsync();
                _reviewedConflict = null;
                Refresh();
                await ServiceProvider.Account.SyncAsync();
                // Only a deliberate retry can clear a review on this player's queue.
                if (retryConflict && ReferenceEquals(_save, ServiceProvider.Save) && _save.IsOnline && _save.NeedsReview)
                    await _save.FlushAsync();
            }
            catch (Exception error)
            {
                Debug.LogWarning($"Sync is unavailable ({error.GetType().Name}).");
            }
            finally
            {
                _busy = false;
                Refresh();
            }
        }
    }
}
