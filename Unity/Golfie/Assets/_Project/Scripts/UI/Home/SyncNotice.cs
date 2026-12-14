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
    /// Offers recovery on the map even when an unfinished round's course is no longer available.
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
        [SerializeField, Required] private string roundPrompt;
        [SerializeField, Required] private string abandonPrompt;
        [SerializeField, Required] private string keepCaption;
        [SerializeField, Required] private string discardCaption;

        private ISaveService _save;
        private IAccountService _account;
        private string _reviewCaption, _retryCaption;
        private (string Conflict, string Round) _reviewed;
        private bool _busy;

        private void Awake()
        {
            _reviewCaption = reviewLabel.text;
            _retryCaption = retryLabel.text;
        }

        private void OnEnable()
        {
            _save = ServiceProvider.Save;
            _account = ServiceProvider.Account;
            if (_account != null) _account.IdentityChanged += Refresh;
            _save.StatusChanged += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            _save.StatusChanged -= Refresh;
            if (_account != null) _account.IdentityChanged -= Refresh;
            _reviewed = default;
        }

        private (string Conflict, string Round) ReviewTarget(out string status)
        {
            if (_account?.RequiresSignIn == true)
            {
                status = restorePrompt;
                return default;
            }

            status = _save.SyncMessage;
            if (_save.CanDiscardPending) return (status, null);
            if (_save.NeedsReview || _save.PendingCount != 0 || (!_save.IsOnline && !_save.HasOfflineAttempt) ||
                _save.ActiveAttempt is not { } attempt) return default;

            if (string.IsNullOrEmpty(status)) status = roundPrompt;
            return (null, attempt.Id);
        }

        private void Refresh() => Show(false);
        public void Review() => Show(true);

        private void Show(bool toggleReview)
        {
            if (_account?.LocalOnly == true)
            {
                panel.SetActive(false);
                return;
            }
            var target = ReviewTarget(out string status);
            if (_reviewed != target) _reviewed = default;
            if (toggleReview) _reviewed = _reviewed == default ? target : default;
            bool confirm = _reviewed != default;
            panel.SetActive(!string.IsNullOrEmpty(status));
            message.text = !confirm ? status : target.Round != null ? abandonPrompt : discardPrompt;
            review.gameObject.SetActive(target != default);
            retry.gameObject.SetActive(_account?.RequiresSignIn != true && (confirm || target.Round == null || !_save.IsOnline));
            review.interactable = retry.interactable = !_busy && !_save.IsSyncing;
            reviewLabel.text = confirm ? keepCaption : _reviewCaption;
            retryLabel.text = confirm ? discardCaption : _retryCaption;
        }

        public async void Retry()
        {
            if (_busy || _save.IsSyncing || !ReferenceEquals(_save, ServiceProvider.Save)) return;
            _busy = true;
            try
            {
                var confirmed = _reviewed;
                // Another device can replace an attempt while the confirmation is open.
                Refresh();
                if (_reviewed != confirmed) return;
                _reviewed = default;
                if (confirmed.Round != null)
                {
                    await ServiceProvider.Economy.AbandonAsync();
                    return;
                }

                bool retryConflict = _save.NeedsReview && confirmed == default;
                if (confirmed.Conflict != null) await _save.DiscardPendingAsync();
                if (!this || !ReferenceEquals(_save, ServiceProvider.Save)) return;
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
