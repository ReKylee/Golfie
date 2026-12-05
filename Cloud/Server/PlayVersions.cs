using System.Globalization;

namespace Golfie.Server;

internal sealed class PlayVersions(string file)
{
    private readonly Lock _lock = new();
    private long[]? _codes;
    private long _refreshAt;

    internal long[] Read(long nowMs)
    {
        lock (_lock)
        {
            if (_codes != null && nowMs < _refreshAt)
                return _codes;

            // A mounted list is authoritative. Never fall back to stale approvals on read failure.
            string list = File.ReadAllText(file);
            var codes = list.Split(',').Select(value => long.Parse(value.Trim(), CultureInfo.InvariantCulture)).ToArray();
            if (codes.Any(v => v <= 0))
                throw new InvalidDataException("Play version codes must be positive.");
            _refreshAt = nowMs + 60_000;
            return _codes = codes;
        }
    }
}
