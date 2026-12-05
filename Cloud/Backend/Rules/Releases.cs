using Rules = (Golfie.Economy.Economy Economy, Golfie.Courses.CourseCatalog Courses);

namespace Golfie.Economy;

internal sealed class Release(string economy, string courses)
{
    public (string Economy, string Courses) Json { get; } = (economy, courses);
    public Rules Rules { get; } = EconomyReader.FromJson(economy, courses);
    public int Version => Rules.Economy.Version;
}

public sealed class Releases
{
    private readonly Dictionary<int, Rules> _history;

    public Rules Current { get; }
    public (string Economy, string Courses) CurrentJson { get; }
    public IapPayouts Payouts { get; }

    internal Releases(Releases? previous, IReadOnlyList<Release> additions)
    {
        if (additions.Count == 0)
            throw new InvalidDataException("Expected a published rules release.");
        _history = previous == null ? new() : new(previous._history);
        int latest = previous?.Current.Economy.Version ?? 0;
        foreach (var release in additions)
        {
            if (release.Version <= latest)
                throw new InvalidDataException($"Expected ascending rules versions. Check release v{release.Version}.");
            _history.Add(release.Version, release.Rules);
            latest = release.Version;
        }
        Current = additions[^1].Rules;
        CurrentJson = additions[^1].Json;
        Payouts = new IapPayouts(_history.Values.Select(release => release.Economy).ToArray());
    }

    // EconomyAuthority checks the version and ID against the protected attempt before granting.
    public Rules For(EconomyRequest request) => request.Action switch
    {
        EconomyAction.Win or EconomyAction.OfflineWin or EconomyAction.Continue or EconomyAction.Undo or EconomyAction.HoleMagnet
            => _history.GetValueOrDefault(request.RulesVersion, Current),
        _ => Current
    };
}
