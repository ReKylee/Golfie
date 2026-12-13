using System;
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
                // Refresh under the existing save gate. New terms require a fresh player action.
                if (checkout.Status == CheckoutStatus.StaleTerms) await RefreshCoreAsync();
                return checkout;
            });

        public Task<string> PrepareAdAsync(AdPlacement placement) =>
            AuthorizeAsync(() => Cloud.PrepareAd(placement));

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
            catch (Exception error) when (IsServiceFailure(error)) { _online = false; throw; }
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
            catch (Exception error) when (IsServiceFailure(error)) { _online = false; throw; }
            finally { ReleaseGate(); }
        }
    }
}
