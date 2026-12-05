namespace Golfie.Economy;

internal static class Proof
{
    internal static bool Valid(string? value) =>
        value is { Length: <= 65536 } && !string.IsNullOrWhiteSpace(value);
}
