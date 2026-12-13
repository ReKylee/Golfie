using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Golfie.Contracts;

namespace Golfie.Save
{
    internal sealed partial class UnitySaveService
    {
        public Task<PurchaseCheckout> PreparePurchaseAsync(PreparePurchaseRequest request) =>
            AuthorizeAsync(async () =>
            {
                var checkout = await Cloud.PreparePurchase(request);
                if (checkout.Status == CheckoutStatus.Authorized)
                {
                    CheckIdentity();
                    await CommitAsync(next => _installation.RetainCheckout(next, request, checkout.ExpiresAt));
                }
                // Refresh under the existing save gate. New terms require a fresh player action.
                else if (checkout.Status == CheckoutStatus.StaleTerms) await RefreshCoreAsync();
                return checkout;
            });

        public Task ReleaseCheckoutAsync(string requestId) => ReleaseCheckoutsAsync(requestId, null);

        // Only a successful native history fetch can retire an interrupted checkout.
        // A deferred or paid order still needs its original terms after the sale ends.
        public Task ReconcileCheckoutsAsync(ISet<string> openOrders) => ReleaseCheckoutsAsync(null, openOrders);

        private async Task ReleaseCheckoutsAsync(string closed, ISet<string> openOrders)
        {
            if (_data.Checkouts == null) return;
            await _gate.WaitAsync();
            try
            {
                CheckActive();
                if (_data.Checkouts == null) return;
                if (closed != null)
                {
                    if (_data.Checkouts.ContainsKey(closed))
                        await CommitAsync(next => next.ReleaseCheckouts(new[] { closed }), prune: true);
                    return;
                }
                if (!IsOnline) return;
                var expired = _data.AbandonedCheckouts(EstimatedServerUnixTime, openOrders);
                if (expired != null) await CommitAsync(next => next.ReleaseCheckouts(expired), prune: true);
            }
            finally { ReleaseGate(); }
        }

        public Task<string> PrepareAdAsync(AdPlacement placement, bool retainReceipt) =>
            AuthorizeAsync(async () =>
            {
                string proof = string.Empty;
                if (_installation.RequiresIntegrity)
                {
                    proof = await _integrity.RequestAsync(RequestFingerprint.PrepareAd(_installation.Profile, placement));
                    CheckIdentity();
                }
                string ticket = await Cloud.PrepareAd(placement, proof);
                if (!retainReceipt || string.IsNullOrEmpty(ticket)) return ticket;
                CheckIdentity();
                if (_data.AdTickets != null && _data.AdTickets.TryGetValue(placement, out var prior))
                {
                    if (prior == ticket) return ticket;
                    // A lost push cannot cause a paid receipt to be overwritten by the next reservation.
                    await RefreshCoreAsync();
                }
                await CommitAsync(next =>
                {
                    next.AdTickets = next.AdTickets == null ? new() : new Dictionary<AdPlacement, string>(next.AdTickets);
                    next.AdTickets[placement] = ticket;
                });
                return ticket;
            });

        private async Task<T> AuthorizeAsync<T>(Func<Task<T>> authorize)
        {
            await _gate.WaitAsync();
            try
            {
                if (!IsOnline || NeedsReview || HasOfflineAttempt || PendingCount != 0)
                    throw new InvalidOperationException("Sync this player before requesting authorization.");
                var result = await authorize();
                CheckIdentity();
                return result;
            }
            catch (Exception error) when (IsServiceFailure(error)) { _connection = Connection.Offline; throw; }
            finally { ReleaseGate(); }
        }

        // Unity IAP must hold the native order until the projected balance has been durably adopted.
        public async Task<PurchaseResult> RedeemPurchaseAsync(RedeemPurchaseRequest request)
        {
            await _gate.WaitAsync();
            try
            {
                CheckIdentity();
                var result = await Cloud.RedeemPurchase(request);
                CheckIdentity();
                if (result?.Status is not (PurchaseStatus.Granted or PurchaseStatus.AlreadyGranted)) return result;
                if (result.Revision <= 0) throw new InvalidDataException("The purchase has no confirmed revision.");

                if (_serverTime == 0 || _data.RequiresPurchaseRefresh(result))
                {
                    await RefreshCoreAsync();
                    if (_data.Revision < result.Revision)
                        throw new InvalidDataException("The purchase grant is not yet visible.");
                }
                else if (result.Revision > _data.Revision)
                {
                    await CommitAsync(next => next.ApplyChanges(result.Revision, result.Changes));
                    CheckIdentity();
                    // A delayed payment can grant a skin after its original sale has ended.
                    if (result.ConfigAssignmentHash != Session.ConfigAssignmentHash)
                    {
                        await _content.PrepareAsync(Session.Definition, _data.Values, allowDownload: true);
                        CheckIdentity();
                    }
                    ProgressChanged?.Invoke();
                }
                return result;
            }
            catch (Exception error) when (IsServiceFailure(error)) { _connection = Connection.Offline; throw; }
            finally { ReleaseGate(); }
        }
    }
}
