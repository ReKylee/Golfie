using System;
using Golfie.Save;
using Golfie.Services;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Displays save status and asks for confirmation before discarding a blocked result.
    /// </summary>
    public sealed class SyncNotice : MonoBehaviour
    {
        [SerializeField, Required] private GameObject panel;
        [SerializeField, Required] private TMP_Text message;
        [SerializeField, Required] private Button review;
        [SerializeField, Required] private TMP_Text reviewLabel;
        [SerializeField, Required] private Button retry;
        [SerializeField, Required] private TMP_Text retryLabel;

        [Header("Messages")]
        [SerializeField, Required] private string restorePrompt;
        [SerializeField, Required] private string discardPrompt;
        [SerializeField, Required] private string keepCaption;
        [SerializeField, Required] private string discardCaption;

        private ISaveService _save;
        private string _reviewCaption, _retryCaption;
        private string _reviewedConflict;
        private bool _busy;

        private void Awake()
        {
            _reviewCaption = reviewLabel.text;
            _retryCaption = retryLabel.text;
        }

        private void OnEnable()
        {
            _save = ServiceProvider.Save;
            _save.StatusChanged += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            _save.StatusChanged -= Refresh;
            _reviewedConflict = null;
        }

        private void Refresh()
        {
            bool signedOut = ServiceProvider.Account?.RequiresSignIn == true;
            string status = signedOut ? restorePrompt : _save.SyncMessage;
            bool canReview = !signedOut && _save.CanDiscardPending;
            if (!canReview || _reviewedConflict != status) _reviewedConflict = null;
            bool confirm = _reviewedConflict != null;
            panel.SetActive(!string.IsNullOrEmpty(status));
            message.text = confirm ? discardPrompt : status;
            review.gameObject.SetActive(canReview);
            review.interactable = retry.interactable = !_busy && !_save.IsSyncing;
            reviewLabel.text = confirm ? keepCaption : _reviewCaption;
            retryLabel.text = confirm ? discardCaption : _retryCaption;
        }

        public void Review()
        {
            _reviewedConflict = _reviewedConflict == null ? _save.SyncMessage : null;
            Refresh();
        }

        public async void Retry()
        {
            if (_busy || _save.IsSyncing) return;
            _busy = true;
            try
            {
                bool retryConflict = _save.NeedsReview && _reviewedConflict == null;
                if (_reviewedConflict != null && _save.CanDiscardPending && _reviewedConflict == _save.SyncMessage)
                    await _save.DiscardPendingAsync();
                _reviewedConflict = null;
                if (!this || !ReferenceEquals(_save, ServiceProvider.Save)) return;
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
                if (this && isActiveAndEnabled) Refresh();
            }
        }
    }
}
