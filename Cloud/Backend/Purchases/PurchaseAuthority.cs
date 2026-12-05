using Golfie.Save;

namespace Golfie.Economy;

public enum Redemption { Rejected, Retry, Blocked, Granted, AlreadyGranted }

public enum PurchaseState { Rejected, Reserved, Fulfilled }

public interface IPurchaseStore : ISaveReader
{
    string PlayerId { get; }
    Task<string?> PreparePurchaseAsync(ShopItem item);
    ValueTask<bool> CommitPurchaseAsync(EconomyReceipt receipt,
        IReadOnlyDictionary<ProgressKey<int>, int> changes, string orderHash);

    internal const string LastPurchase = "eco_last_purchase";
    internal static bool ValidOrderHash(string? hash) =>
        hash is { Length: 64 } && hash.All(char.IsAsciiHexDigitUpper);
}

public interface IPurchaseLedger
{
    // Atomically bind an order to one account, listing and uSKU. Pending payouts pin the rules version.
    Task<PurchaseState> ReserveAsync(string orderHash, string playerId, string catalogListingId, string uSku, int rulesVersion);
    Task CompleteAsync(string orderHash, string playerId);
    Task<bool> IsFulfilledAsync(string orderHash, string playerId, string catalogListingId, string uSku, int rulesVersion);
}

// Construct per invocation. The host supplies the authenticated store and approved dependencies.
public sealed class PurchaseAuthority(IapPayouts payouts, IPurchaseStore store,
    IEconomyVerifier integrity, IPurchaseVerifier billing, IPurchaseLedger ledger)
{
    public async Task<Redemption> RedeemAsync(string catalogListingId, string uSku, string evidence, string proof,
        CancellationToken cancellationToken = default)
    {
        if (!Shop.IsListingId(catalogListingId) || !Item.IsUSku(uSku) ||
            !Proof.Valid(evidence) || !Proof.Valid(proof) ||
            !payouts.TryGet(catalogListingId, uSku, out var terms))
            return Redemption.Rejected;

        string player = store.PlayerId;
        if (!await integrity.VerifyAsync(ProofHash.Purchase(player, catalogListingId, uSku, evidence), proof))
            return Redemption.Rejected;
        var order = await billing.VerifyAsync(player, uSku, evidence, cancellationToken);
        if (order == null || order.PlayerId != player || order.USku != uSku ||
            string.IsNullOrWhiteSpace(order.Provider) || string.IsNullOrWhiteSpace(order.PurchaseKey))
            return Redemption.Rejected;

        string hash = order.LedgerKey;
        if (order.AlreadyAcknowledged)
            return await ledger.IsFulfilledAsync(hash, player, catalogListingId, order.USku, terms.Version)
                ? Redemption.AlreadyGranted : Redemption.Rejected;

        var result = await FulfillAsync(hash, player, catalogListingId, terms.Item, terms.Version);
        // Finish a durable grant even after disconnect. Redelivery retries a failed acknowledgement.
        if (result is Redemption.Granted or Redemption.AlreadyGranted)
            await billing.AcknowledgeAsync(order, evidence);
        return result;
    }

    private async Task<Redemption> FulfillAsync(string hash, string player, string catalogListingId, ShopItem item, int version)
    {
        // Read the receipt lock BEFORE checking the ledger. If another worker grants after
        // this read, our commit loses the lock. Complete a recorded grant before replacing
        // its marker, even if the previous worker died before updating the ledger.
        string? previous = await store.PreparePurchaseAsync(item);
        if (previous != null)
            await ledger.CompleteAsync(previous, player);
        var state = await ledger.ReserveAsync(hash, player, catalogListingId, item.USku, version);
        if (state != PurchaseState.Reserved)
            return state == PurchaseState.Fulfilled ? Redemption.AlreadyGranted : Redemption.Rejected;

        var changes = new Dictionary<ProgressKey<int>, int>();
        if (!item.TryGrant(store, changes, paid: true))
            return Redemption.Blocked;

        var head = store.Load(SaveKeys.LastReceipt);
        var receipt = new EconomyReceipt(EconomyStatus.Applied, Guid.NewGuid(), checked(head.Revision + 1),
            hash, EconomyAction.Redeem, version, head.Attempt, store.BalanceDelta(CurrencyType.Coins, changes),
            store.BalanceDelta(CurrencyType.Diamonds, changes), uSku: item.USku, catalogListingId: catalogListingId,
            offline: head.Offline, lastWinHash: head.LastWinHash);
        if (!await store.CommitPurchaseAsync(receipt, changes, hash))
            return Redemption.Retry;
        await ledger.CompleteAsync(hash, player);
        return Redemption.Granted;
    }
}
