using System.Globalization;

namespace Olympus.Sync.Contracts;

/// <summary>One synced record in a sync check: its table, Uid and the hash of its payload (<see cref="SyncPayload.Hash"/>).</summary>
public sealed record SyncCheckEntry(string Table, string Uid, string Hash);

/// <summary>What two sync checks disagree on.</summary>
public sealed record SyncCheckDifference(
    IReadOnlyList<SyncCheckEntry> OnlyInFirst,
    IReadOnlyList<SyncCheckEntry> OnlyInSecond,
    IReadOnlyList<(SyncCheckEntry First, SyncCheckEntry Second)> Different)
{
    public bool Same => OnlyInFirst.Count == 0 && OnlyInSecond.Count == 0 && Different.Count == 0;
}

/// <summary>
/// The sync check (pilot evidence, D236): every synced record a computer or the sync service holds, as table, Uid and payload
/// hash, one per line, sorted. Two computers that are in step write the same lines; the service writes the same lines for
/// the records it holds. The file is plain text so it can be compared with any tool:
/// <code>
/// # Olympus sync check 1
/// # source: Laptop 1
/// # made: 2026-12-11T17:02:11Z
/// Sites	3f…	9a…
/// </code>
/// </summary>
public static class SyncCheck
{
    public const string Header = "# Olympus sync check 1";
    private const string SourcePrefix = "# source: ";
    private const string MadePrefix = "# made: ";

    /// <summary>Writes the entries, sorted by table then Uid (ordinal), after the header.</summary>
    public static void Write(TextWriter writer, string source, DateTimeOffset made, IEnumerable<SyncCheckEntry> entries)
    {
        writer.NewLine = "\n";
        writer.WriteLine(Header);
        writer.WriteLine(SourcePrefix + OneLine(source));
        writer.WriteLine(MadePrefix + made.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        foreach (var e in Sorted(entries)) writer.WriteLine($"{e.Table}\t{e.Uid}\t{e.Hash}");
    }

    /// <summary>Reads a file written by <see cref="Write"/>. Throws <see cref="FormatException"/> for anything else.</summary>
    public static IReadOnlyList<SyncCheckEntry> Read(TextReader reader, out string source)
    {
        source = "";
        if (reader.ReadLine() != Header) throw new FormatException("This is not an Olympus sync check file.");
        var entries = new List<SyncCheckEntry>();
        var lineNumber = 1;
        while (reader.ReadLine() is { } line)
        {
            lineNumber++;
            if (line.Length == 0) continue;
            if (line.StartsWith(SourcePrefix, StringComparison.Ordinal)) source = line[SourcePrefix.Length..];
            if (line.StartsWith('#')) continue;
            var parts = line.Split('\t');
            if (parts.Length != 3 || parts.Any(p => p.Length == 0))
                throw new FormatException($"Line {lineNumber} of the sync check is not \"table, Uid, hash\".");
            entries.Add(new SyncCheckEntry(parts[0], parts[1], parts[2]));
        }

        return entries;
    }

    /// <summary>The records only one side holds and those both hold with different contents.</summary>
    public static SyncCheckDifference Compare(IEnumerable<SyncCheckEntry> first, IEnumerable<SyncCheckEntry> second)
    {
        var a = first.ToDictionary(e => (e.Table, e.Uid));
        var b = second.ToDictionary(e => (e.Table, e.Uid));
        var onlyFirst = Sorted(a.Values.Where(e => !b.ContainsKey((e.Table, e.Uid)))).ToList();
        var onlySecond = Sorted(b.Values.Where(e => !a.ContainsKey((e.Table, e.Uid)))).ToList();
        var different = Sorted(a.Values.Where(e => b.TryGetValue((e.Table, e.Uid), out var other) && other.Hash != e.Hash))
            .Select(e => (e, b[(e.Table, e.Uid)])).ToList();
        return new SyncCheckDifference(onlyFirst, onlySecond, different);
    }

    private static IEnumerable<SyncCheckEntry> Sorted(IEnumerable<SyncCheckEntry> entries) =>
        entries.OrderBy(e => e.Table, StringComparer.Ordinal).ThenBy(e => e.Uid, StringComparer.Ordinal);

    private static string OneLine(string text) => text.Replace('\r', ' ').Replace('\n', ' ').Trim();
}
