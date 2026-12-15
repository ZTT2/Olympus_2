namespace Olympus.Sync.Contracts;

/// <summary>
/// The imported tests that a signed test was compared with (<c>TestSessions.ComparedImports</c>, Q37): their Uids with a space between,
/// written with the signature and locked with it. The report of a signed test made again shows exactly these as previous values and
/// trend points, so an import that came to this computer later never changes it, whatever the dates say. An import is not undone while a test names one of its tests.
/// </summary>
public static class ComparedImports
{
    public const string Column = "ComparedImports";

    /// <summary>The most imported tests one signature names: the newest ones, more than any report shows.</summary>
    public const int Most = 50;

    public static IReadOnlyList<string> Parse(string? stored) =>
        stored?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList() ?? [];

    /// <summary>The stored text of <paramref name="uids"/>; null for none.</summary>
    public static string? Text(IEnumerable<string> uids) => string.Join(' ', uids.Take(Most)) is { Length: > 0 } text ? text : null;
}
