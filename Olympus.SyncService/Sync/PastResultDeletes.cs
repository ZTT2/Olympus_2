using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Sync.PastResultWriteCheck;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of an undo of imported past results (Q37) in one push batch: only the account that imported, or an
/// administrator, and all or nothing. While anything uses one of the import's tests (what <c>PastResultImports.Dependents</c> lists on the
/// computer: a signed test that compared with it, a follow-up, a retest, an image series, a sent report, a file or a comment), every
/// delete of the import is refused, so it comes back whole on the computer that tried. The order of the deletes in the batch does not
/// matter: a dependent or a test that the same batch deletes is judged first. The answer per import is worked out once per batch.
/// </summary>
public sealed class PastResultDeletes(Account account, IRowWriter rows)
{
    private const string ImportColumn = "ImportID";

    private static readonly (string Table, string? Child, string Column)[] Uses =
    [
        ("TestIssues", null, "SessionID"), ("TestIssues", null, "RetestSessionID"), (Sessions, null, "RetestOfSessionID"), ("ImageSeries", null, "TestSessionID"),
        ("ImageSeries", "ImageSeriesTests", "TestSessionID"), ("ReportDeliveries", null, "SessionID"), (PastResultWriteCheck.Files, null, "EntityUid"), ("RecordComments", null, "EntityUid")
    ];

    private readonly Dictionary<string, bool> _used = new(StringComparer.Ordinal);

    /// <summary>
    /// Why the delete of <paramref name="stored"/> is refused (<see cref="ChangeReason"/>), or null. <paramref name="deletedWith"/> are the
    /// Uids of its delete group; <paramref name="judgeFirst"/> judges the group another record has in this batch, if any.
    /// </summary>
    public string? Refusal(StoredRow stored, IReadOnlySet<string> deletedWith, Action<string> judgeFirst)
    {
        if (stored.Deleted || !(Is(stored.Table, Sessions) || Is(stored.Table, Imports) || Is(stored.Table, PastResultWriteCheck.Files))) return null;
        var payload = JsonNode.Parse(stored.Payload)!.AsObject();
        var row = SyncPayload.Row(payload);
        if (Is(stored.Table, Sessions))
        {
            if (!IsImported(payload)) return null;
            if (!Owns(account, row)) return ChangeReason.Forbidden;
            return IsUsed(SyncPayload.LinkUid(row, ImportColumn) ?? stored.Uid, stored.Uid, judgeFirst) ? ChangeReason.ImportUsed : null;
        }

        var import = Is(stored.Table, Imports) ? stored.Uid : OnImport(payload) ? Text(row, "EntityUid") : null;
        if (import is null || rows.Find(import) is not { } record || !Is(record.Table, Imports)) return null;
        if (!Owns(account, Fields(record))) return ChangeReason.Forbidden;
        // The import and its file stay as long as one of its tests does.
        foreach (var test in TestsOf(import).Where(t => !deletedWith.Contains(t))) judgeFirst(test);
        var left = TestsOf(import);
        if (left.Count > 0 && IsUsed(import, null, judgeFirst)) return ChangeReason.ImportUsed;
        return left.Any(t => !deletedWith.Contains(t)) ? ChangeReason.StillLinked : null;
    }

    /// <summary>True for a part of an import: its record, one of its tests or its source file.</summary>
    public static bool Covers(StoredRow row) =>
        Is(row.Table, Imports) || IsImportedTest(row) || (Is(row.Table, PastResultWriteCheck.Files) && OnImport(JsonNode.Parse(row.Payload)!.AsObject()));

    private IReadOnlyList<string> TestsOf(string import) => rows.LiveNaming(Sessions, null, ImportColumn, [import]);

    /// <param name="key">The import, or the test itself when it names none.</param>
    private bool IsUsed(string key, string? test, Action<string> judgeFirst)
    {
        if (_used.TryGetValue(key, out var known)) return known;
        var tests = TestsOf(key).Append(test).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        var users = Uses.SelectMany(u => rows.LiveNaming(u.Table, u.Child, u.Column, tests)).Concat(ComparingWith(tests))
            .Except(tests, StringComparer.Ordinal).Distinct(StringComparer.Ordinal).ToList();
        foreach (var user in users) judgeFirst(user);
        return _used[key] = users.Any(u => rows.FindHead(u) is { Deleted: false });
    }

    /// <summary>The signed tests of the same units whose previous values or trend showed one of <paramref name="tests"/> (<see cref="ComparedImports"/>).</summary>
    private IEnumerable<string> ComparingWith(IReadOnlyCollection<string> tests) =>
        tests.Select(t => rows.Find(t)?.ParentUid).OfType<string>().Distinct(StringComparer.Ordinal).ToList()
            .SelectMany(unit => rows.ChildStubs(unit, Sessions, ComparedImports.Column, "SignedDate"))
            .Where(s => !string.IsNullOrWhiteSpace(s[1]) && ComparedImports.Parse(s[0]).Intersect(tests, StringComparer.Ordinal).Any())
            .Select(s => s.Uid);
}
