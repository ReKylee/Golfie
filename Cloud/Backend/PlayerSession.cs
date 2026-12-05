using Golfie.Economy;
using Golfie.Save;

namespace Golfie.Backend;

public sealed record Account(int RulesVersion, ConfirmedSnapshot Snapshot);
public sealed record Change(EconomyReceipt Receipt, IReadOnlyDictionary<string, int>? Values);

// One authenticated invocation. Neither the prepared save nor the EF context can be shared.
public sealed class PlayerSession(CloudSaveTransactions save, PurchaseDbContext ledger, ReleaseProvider releases)
{
    public string PlayerId => save.PlayerId;

    public async Task<Account?> OpenAsync(string proof, IEconomyVerifier integrity, CancellationToken cancellation)
    {
        if (!Proof.Valid(proof) || !await integrity.VerifyAsync(ProofHash.Account(PlayerId), proof))
            return null;
        var rules = await releases.GetAsync(ledger, cancellation);
        return new Account(rules.Current.Economy.Version, await save.OpenAccountAsync(ledger));
    }

    public async Task<Account?> ReadAsync(CancellationToken cancellation)
    {
        var rules = await releases.GetAsync(ledger, cancellation);
        var snapshot = await save.ReadSnapshotAsync();
        return snapshot == null ? null : new Account(rules.Current.Economy.Version, snapshot);
    }

    public async Task<Change> ExecuteAsync(EconomyRequest request, string proof,
        IEconomyVerifier integrity, CancellationToken cancellation)
    {
        var approved = await releases.GetAsync(ledger, cancellation);
        var (rules, courses) = approved.For(request);
        var authority = new EconomyAuthority(rules, courses, save, integrity);
        var receipt = await authority.ExecuteAsync(request, proof);
        return new Change(receipt, save.CommittedValues);
    }

    public async Task<bool> PreflightAsync(string catalogListingId, string uSku, CancellationToken cancellation)
    {
        var approved = await releases.GetAsync(ledger, cancellation);
        return await save.PreflightAsync(approved.Current.Economy, catalogListingId, uSku);
    }

    public async Task<(Redemption Outcome, Change? Grant)> RedeemAsync(string catalogListingId, string uSku, string evidence,
        string proof, IEconomyVerifier integrity, IPurchaseVerifier billing, CancellationToken cancellation)
    {
        var approved = await releases.GetAsync(ledger, cancellation);
        var authority = new PurchaseAuthority(approved.Payouts, save, integrity, billing, ledger);
        var outcome = await authority.RedeemAsync(catalogListingId, uSku, evidence, proof, cancellation);
        return (outcome, outcome == Redemption.Granted
            ? new Change(save.Load(SaveKeys.LastReceipt), save.CommittedValues)
            : null);
    }
}
