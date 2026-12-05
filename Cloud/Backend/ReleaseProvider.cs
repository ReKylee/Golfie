using System.Data;
using System.Text;
using Golfie.Economy;
using Golfie.Save;
using Microsoft.EntityFrameworkCore;

namespace Golfie.Backend;

public sealed class ReleaseProvider(string scope)
{
    private const int MaxDocumentBytes = 1024 * 1024;
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private volatile Releases? _cached;
    public string Scope { get; } = scope;

    // Price each request at admission. Requests already in flight keep their immutable snapshot.
    public async Task<Releases> GetAsync(PurchaseDbContext db, CancellationToken cancellationToken = default)
    {
        var previous = _cached;
        var head = await db.Set<PublishedRelease>().OrderByDescending(row => row.Version)
            .Select(row => new { row.Scope, row.Version }).FirstOrDefaultAsync(cancellationToken);
        if (head == null || head.Scope != Scope || head.Version < previous?.Current.Economy.Version)
            throw new InvalidDataException("Missing or incompatible published rules. Check the ledger and environment.");
        if (head.Version == previous?.Current.Economy.Version)
            return previous;

        await _refresh.WaitAsync(cancellationToken);
        try
        {
            previous = _cached;
            if (previous != null && previous.Current.Economy.Version >= head.Version)
                return previous;

            var additions = await ReadArchiveAsync(db, Scope, previous?.Current.Economy.Version, cancellationToken);
            var updated = new Releases(previous, additions);
            if (updated.Current.Economy.Version < head.Version)
                throw new InvalidDataException("The release archive moved backwards.");
            _cached = updated;
            return updated;
        }
        finally
        {
            _refresh.Release();
        }
    }

    public static async Task<(string Economy, string Courses)> ReadAsync(string directory,
        CancellationToken cancellationToken = default)
    {
        Task<string> ReadFile(string name)
        {
            string path = Path.Combine(directory, name);
            if (new FileInfo(path).Length > MaxDocumentBytes)
                throw new InvalidDataException($"{name} exceeds 1 MiB.");
            return File.ReadAllTextAsync(path, new UTF8Encoding(false, true), cancellationToken);
        }

        return (await ReadFile("economy.json"), await ReadFile("courses.json"));
    }

    public static async Task PublishAsync(PurchaseDbContext db, string scope, (string Economy, string Courses) documents,
        CancellationToken cancellationToken = default)
    {
        var release = Parse(documents.Economy, documents.Courses);
        // Concurrent publishers must validate against the same ordered history or abort.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var history = await ReadArchiveAsync(db, scope, null, cancellationToken);
        if (history.Count > 0 && history[^1].Version >= release.Version)
        {
            if (history[^1].Json != release.Json)
                throw new InvalidDataException("Published releases are immutable. Increase the version to change terms or roll back.");
            return;
        }

        // Reject payout changes for any historical SKU before making the new terms visible.
        history.Add(release);
        _ = new Releases(null, history);
        db.Add(new PublishedRelease
        {
            Version = release.Version, Scope = scope,
            EconomyJson = release.Json.Economy, CoursesJson = release.Json.Courses
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task<List<Release>> ReadArchiveAsync(
        PurchaseDbContext db, string scope, int? after, CancellationToken cancellationToken)
    {
        var rows = db.Set<PublishedRelease>().AsNoTracking();
        if (after.HasValue)
            rows = rows.Where(row => row.Version > after.Value);
        var history = new List<Release>();
        await foreach (var row in rows.OrderBy(row => row.Version).AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            if (row.Scope != scope)
                throw new InvalidDataException("The ledger belongs to a different project or environment.");
            var release = Parse(row.EconomyJson, row.CoursesJson);
            if (release.Version != row.Version)
                throw new InvalidDataException($"Archived rules v{row.Version} have an inconsistent version.");
            history.Add(release);
        }
        return history;
    }

    private static Release Parse(string economy, string courses)
    {
        if (Encoding.UTF8.GetByteCount(economy) > MaxDocumentBytes || Encoding.UTF8.GetByteCount(courses) > MaxDocumentBytes)
            throw new InvalidDataException("Each release document must fit in 1 MiB.");
        var release = new Release(economy, courses);
        CloudSaveTransactions.Validate(release.Rules.Economy);
        return release;
    }
}
