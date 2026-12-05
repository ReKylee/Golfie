using System;
using Golfie.Economy;
using Golfie.Save;
using Golfie.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    internal sealed class SyncNotice
    {
        private readonly ServerEconomyService _server;
        private readonly Image _panel;
        private readonly TMP_Text _message, _left, _right;
        private readonly Button _retry, _review;
        private Guid _reviewed;

        public SyncNotice(RectTransform parent, TMP_FontAsset font, ServerEconomyService server)
        {
            _server = server;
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

        private Guid Conflict => _server.NeedsReview && ServiceProvider.Save is ProfileSaveService save &&
            save.Pending.Count > 0 ? save.Pending[0].RequestId : Guid.Empty;

        public void Refresh()
        {
            if (_reviewed != Conflict) _reviewed = Guid.Empty;
            bool confirm = _reviewed != Guid.Empty;
            string message = _server.SyncMessage;
            _panel.gameObject.SetActive(!string.IsNullOrEmpty(message));
            _message.rectTransform.anchorMax = new Vector2(_server.NeedsReview ? 0.6f : 0.8f, 1);
            _message.text = confirm ? "Discard this pending result? Your server balance stays." : message;
            _review.gameObject.SetActive(_server.NeedsReview);
            _review.interactable = _retry.interactable = !_server.IsSyncing;
            _left.text = confirm ? "Keep" : "Review";
            _right.text = confirm ? "Discard" : "Retry";
        }

        private void Review()
        {
            _reviewed = _reviewed == Guid.Empty ? Conflict : Guid.Empty;
            Refresh();
        }

        private async void Retry()
        {
            if (_server.IsSyncing) return;
            if (_reviewed != Guid.Empty && _reviewed == Conflict)
                _server.DiscardConflict();
            _reviewed = Guid.Empty;
            _review.interactable = _retry.interactable = false;
            try { await _server.SyncAsync(); }
            catch (Exception error) { Debug.LogException(error); }
        }
    }
}
