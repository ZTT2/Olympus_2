using System.Globalization;
using System.Text.Json.Nodes;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Sync;

/// <summary>
/// The sync service's check of imported past results (Q37, Q38): the imports (<c>PastResultImports</c>), the imported tests (a
/// <c>TestSessions</c> row with <c>Status</c> Imported) and the kept source file (<c>RecordAttachments</c> on an import). A staff account
/// adds them in its own name only (an administrator may also send another account's, as the first upload does); the name columns get the
/// account's name from its <c>Users</c> row. An imported test carries no signature, retest, release or review, says when it was imported,
/// and never changes; a test done in Olympus never gets the import marks and never becomes an imported one. Only the account that imported,
/// or an administrator, deletes them, and not once a test signed after the import compares with them. No client or trainee account
/// writes any.
/// </summary>
public static class PastResultWriteCheck
{
    public const string Imports = "PastResultImports", Imported = "Imported";
    private const string Sessions = "TestSessions", Files = "RecordAttachments";
    private const string UserColumn = "ImportedByUserID", NameColumn = "ImportedBy", DateColumn = "ImportedDate";

    private static readonly string[] Marks = ["ImportID", DateColumn, UserColumn, NameColumn, "OriginalDateText"];

    /// <summary>What an imported test never has: it was not signed, retested, released or worked out in Olympus.</summary>
    private static readonly string[] NeverSet =
        ["SignedBy", "SignedCredentials", "SignedDate", "RetestOfSessionID", "SuiteVersionID", "ReleaseID", "ReportTemplate", "TemplateVersionID", TraineeWrites.CreatorColumn];

    /// <summary>True when the write concerns an import: its record, its file, or a test that is, was or claims to be imported.</summary>
    public static bool Concerns(TableDef table, JsonObject merged, JsonObject? storedPayload) =>
        Is(table, Imports) || (Is(table, Files) && (OnImport(merged) || (storedPayload is not null && OnImport(storedPayload))))
        || (Is(table, Sessions) && (IsImported(merged) || (storedPayload is not null && IsImported(storedPayload)) || Marks.Any(c => IsSet(SyncPayload.Row(merged)[c]))));

    public static bool Allows(Account account, TableDef table, JsonObject merged, StoredRow? stored, JsonObject? storedPayload, IRowWriter? rows, DateTimeOffset now)
    {
        if (!AccessLevel.IsStaff(account.AccessLevel) || account.UserUid is not { } me || rows is null) return false;
        var row = SyncPayload.Row(merged);
        if (stored is not null && storedPayload is not null)
        {
            // Never changed. Sending back the stored row is no change, and it brings a deleted one back only for who may delete it.
            if (SyncPayload.Canonical(merged) != SyncPayload.Canonical(storedPayload)) return false;
            return !stored.Deleted || Owns(account, Is(table, Files) ? ImportOf(row, rows) ?? row : row);
        }

        if (Is(table, Files)) return rows.Find(Text(row, "EntityUid") ?? string.Empty) is not { Deleted: false } import || Owns(account, Fields(import));
        if (When(row[DateColumn]) is not { } at || at > now + ConflictResolver.MaxClockLead) return false;
        var by = SyncPayload.LinkUid(row, UserColumn);
        if (by != me && account.AccessLevel != AccessLevel.Administrator) return false;
        if (Is(table, Sessions))
        {
            if (!IsImported(merged) || NeverSet.Any(c => IsSet(row[c])) || (SyncPayload.Integer(row, "Version") ?? 1) != 1) return false;
            if (When(row["TestDate"]) is not { } day || day > at.AddDays(1)) return false;
            // An import of another account is not added to.
            if (SyncPayload.LinkUid(row, "ImportID") is { } importUid && rows.Find(importUid) is { } import
                && (!Is(import.Table, Imports) || SyncPayload.LinkUid(Fields(import), UserColumn) != by)) return false;
        }

        if (by is null) return true;   // an administrator's first upload of an import whose account is gone keeps the name as it was
        if (rows.Find(by) is not { Deleted: false, Table: "Users" } user) return false;
        row[NameColumn] = ClientWrites.DisplayName(Fields(user));
        return true;
    }

    /// <summary>
    /// True when the delete of <paramref name="stored"/> is refused: another account's import, or an import that still has (or whose tests
    /// are) something a later signed test compares with. <paramref name="deletedWith"/> are the Uids of the same delete group.
    /// </summary>
    public static bool RefusesDelete(Account account, StoredRow stored, IReadOnlySet<string> deletedWith, IRowWriter rows)
    {
        if (stored.Deleted) return false;
        var payload = JsonNode.Parse(stored.Payload)!.AsObject();
        var row = SyncPayload.Row(payload);
        if (Is(stored.Table, Sessions) && IsImported(payload)) return !Owns(account, row) || IsComparedWith(stored, row, rows);
        if (Is(stored.Table, Imports)) return !Owns(account, row) || HasTests(stored.Uid, deletedWith, rows);
        if (!Is(stored.Table, Files) || !OnImport(payload)) return false;
        // The source file stays as long as its import does: it goes with it, or after its tests.
        return ImportOf(row, rows) is { } import && (!Owns(account, import) || HasTests(Text(row, "EntityUid")!, deletedWith, rows));
    }

    private static readonly RequiredLink[] ImportLink = [new(Sessions, null, "ImportID")];

    private static bool HasTests(string importUid, IReadOnlySet<string> deletedWith, IRowWriter rows) =>
        rows.LiveReferrers(importUid, ImportLink).Any(s => !deletedWith.Contains(s.Uid));

    /// <summary>A test of the same unit, of that day or later, signed since the import: it shows these values. Reads three columns of the unit's tests.</summary>
    private static bool IsComparedWith(StoredRow stored, JsonObject row, IRowWriter rows)
    {
        if (stored.ParentUid is not { } unit || When(row[DateColumn]) is not { } imported || When(row["TestDate"]) is not { } day) return false;
        return rows.ChildStubs(unit, Sessions, "SignedDate", "TestDate", "Status")
            .Any(s => s.Uid != stored.Uid && s[2] == "Complete" && When(s[0]) is { } signed && signed >= imported && When(s[1]) is { } tested && tested >= day);
    }

    private static bool Owns(Account account, JsonObject row) =>
        account.AccessLevel == AccessLevel.Administrator || (account.AccessLevel == AccessLevel.Physicist && account.UserUid is { } me && SyncPayload.LinkUid(row, UserColumn) == me);

    private static JsonObject? ImportOf(JsonObject file, IRowWriter rows) =>
        Text(file, "EntityUid") is { } uid && rows.Find(uid) is { } import && Is(import.Table, Imports) ? Fields(import) : null;

    private static bool IsImported(JsonObject payload) => Text(SyncPayload.Row(payload), "Status") == Imported;

    private static bool OnImport(JsonObject payload) => string.Equals(Text(SyncPayload.Row(payload), "EntityTable"), Imports, StringComparison.OrdinalIgnoreCase);

    private static JsonObject Fields(StoredRow row) => SyncPayload.Row(JsonNode.Parse(row.Payload)!.AsObject());

    private static bool Is(TableDef table, string name) => Is(table.Name, name);

    private static bool Is(string table, string name) => string.Equals(table, name, StringComparison.OrdinalIgnoreCase);

    private static bool IsSet(JsonNode? node) => node is not null && !(node is JsonValue v && v.TryGetValue<string>(out var s) && string.IsNullOrWhiteSpace(s));

    private static string? Text(JsonObject row, string column) => row[column] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static DateTimeOffset? When(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? When(s) : null;

    private static DateTimeOffset? When(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;
}
