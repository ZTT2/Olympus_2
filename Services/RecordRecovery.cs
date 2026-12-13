using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>The kinds of record that Recover a Record… brings back from a backup (ADM.19).</summary>
public enum RecoveryKind
{
    Site,
    Unit,
    Test
}

/// <summary>How a record of the backup stands in the current database.</summary>
public enum RecoveryState
{
    /// <summary>The current record holds the same values as the backup copy.</summary>
    Same,

    /// <summary>The current record was changed after the backup was made.</summary>
    Changed,

    /// <summary>The record is not in the current database (it was deleted after the backup was made).</summary>
    Deleted
}

/// <summary>One record of a backup, as the list of Recover a Record… shows it.</summary>
public sealed record RecoverableRecord(RecoveryKind Kind, string Uid, string Label, string Detail, RecoveryState State)
{
    public string StateText => State switch
    {
        RecoveryState.Deleted => "Deleted now",
        RecoveryState.Changed => "Changed since",
        _ => "Same as now"
    };

    public bool IsDeleted => State == RecoveryState.Deleted;

    public bool IsChanged => State == RecoveryState.Changed;

    public bool IsSame => State == RecoveryState.Same;
}

/// <summary>One field of the side-by-side view: the backup's value and the current value (null: not there).</summary>
public sealed record RecoveryField(string Column, string Label, string? Backup, string? Current)
{
    public bool Differs => !string.Equals(Backup ?? string.Empty, Current ?? string.Empty, StringComparison.Ordinal);

    /// <summary>The backup's value for the list of a deleted record (a dash when empty).</summary>
    public string BackupText => string.IsNullOrWhiteSpace(Backup) ? "—" : Backup;
}

/// <summary>
/// A backup's record against the current database, field by field. <see cref="Brings"/> lists what a restore of a deleted
/// record brings back with it ("14 tests", "2 follow-ups"); <see cref="Refusal"/> says why it cannot be restored, or is null.
/// <see cref="CurrentSignature"/> is what the current record held when compared: the restore refuses when it changed since.
/// </summary>
public sealed record RecoveryComparison(
    RecoverableRecord Record, IReadOnlyList<RecoveryField> Fields, IReadOnlyList<string> Brings, string? Refusal, string CurrentSignature)
{
    public bool HasDifferences => Record.State == RecoveryState.Deleted || Fields.Any(f => f.Differs);

    public bool CanRestore => Refusal is null && HasDifferences;
}

/// <summary>What a restore did: how many records came back or changed, and the sentence for the user.</summary>
public sealed record RecoveryResult(int Records, string Message);

/// <summary>
/// Recover a Record… (ADM.19): opens a backup read-only, lists its sites, units or tests with how each stands now (Deleted
/// now, Changed since, Same as now), compares one with the current database field by field, and restores it. A changed record
/// gets the backup's values (and its results) only after the administrator saw both side by side; a deleted one comes back
/// with the records that went with it (a unit's tests, unit reports and service calls; a test's follow-ups and report
/// deliveries; a site's contacts). The write goes through the current database's own connection with the sync triggers
/// active, so the restored record is queued for sync like an edit (an edit beats a delete on the service, §8.4); it keeps its
/// Uid. Signed tests are never replaced. Administrators only; each restored record gets a Restored audit row naming the backup.
/// Table and column lists come from the sync catalogue, so a column added later is restored without a change here.
/// </summary>
public static partial class RecordRecovery
{
    public const string Refusal = "Only an administrator can recover a record from a backup.";

    internal const string OldBackup = "This backup is older than record recovery (its records have no record IDs). Use Restore Selected to restore the whole database.";

    internal const string ChangedMeanwhile = "The record changed while you were comparing it. Compare it again before restoring.";

    /// <summary>The most records the list shows; the search narrows it.</summary>
    public const int ListLimit = 500;

    /// <summary>A record that goes with its parent: the rows of <see cref="Table"/> whose <see cref="LinkColumn"/> names it.</summary>
    private sealed record Dependent(string Table, string LinkColumn, string? Entity, string One, string Many, Dependent[] Then);

    private sealed record KindDef(RecoveryKind Kind, string Table, string Entity, string Noun, Dependent[] Dependents);

    private static readonly Dependent[] TestDependents =
    [
        new("TestIssues", "SessionID", "TestIssue", "follow-up", "follow-ups", []),
        new("ReportDeliveries", "SessionID", null, "report delivery", "report deliveries", []),
    ];

    private static readonly KindDef[] Kinds =
    [
        new(RecoveryKind.Site, "Sites", "Site", "site", [new("SiteContacts", "SiteID", "SiteContact", "contact", "contacts", [])]),
        new(RecoveryKind.Unit, "Units", "Unit", "unit",
        [
            new("TestSessions", "UnitID", "TestSession", "test", "tests", TestDependents),
            new("UnitReports", "UnitID", "UnitReport", "unit report", "unit reports", []),
            new("ServiceCalls", "UnitID", "ServiceCall", "service call", "service calls", []),
        ]),
        new(RecoveryKind.Test, "TestSessions", "TestSession", "test", TestDependents),
    ];

    private static KindDef Def(RecoveryKind kind) => Kinds.Single(k => k.Kind == kind);

    private static TableDef Table(string name) => SyncSchema.Find(name) ?? throw new InvalidOperationException($"{name} is not in the sync catalogue.");

    /// <summary>The key a backup file is opened with: none for a plain file, else the given one or this computer's device key.</summary>
    private static DatabaseKey? KeyFor(string path, DatabaseKey? backupKey) =>
        DatabaseEncryption.IsPlainFile(path) ? null : backupKey ?? GlobalConfig.databaseKey;

    private static Source OpenBackup(string path, DatabaseKey? backupKey)
    {
        if (!File.Exists(path)) throw new InvalidOperationException("The backup file doesn't exist.");
        return Source.OpenBackup(path, KeyFor(path, backupKey));
    }

    // ------------------------------------------------------------------ the list

    /// <summary>
    /// The backup's records of <paramref name="kind"/> whose label or detail holds <paramref name="search"/> (all when blank),
    /// deleted ones first, at most <see cref="ListLimit"/>, each with how it stands in the current database.
    /// </summary>
    public static IReadOnlyList<RecoverableRecord> Records(string backupPath, RecoveryKind kind, string? search = null, DatabaseKey? backupKey = null)
    {
        ClientAccess.EnsureAdministrator(Refusal);
        var def = Def(kind);
        var table = Table(def.Table);
        using var backup = OpenBackup(backupPath, backupKey);
        using var current = Source.OpenCurrent();
        if (!backup.Has(table.Name, SyncSchema.UidColumn)) throw new InvalidOperationException(OldBackup);

        var columns = ContentColumns(table, backup, current);
        var backupRows = backup.Rows(table.Name, $"{SyncSchema.UidColumn} IS NOT NULL");
        var currentRows = current.Rows(table.Name, $"{SyncSchema.UidColumn} IS NOT NULL")
            .GroupBy(r => r.Text(SyncSchema.UidColumn)!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var backupChildren = ChildSignatures(backup, current, table);
        var currentChildren = ChildSignatures(current, backup, table);

        var text = search?.Trim();
        var result = new List<RecoverableRecord>();
        foreach (var row in backupRows)
        {
            var uid = row.Text(SyncSchema.UidColumn)!;
            var (label, detail) = Describe(backup, kind, row);
            if (!string.IsNullOrEmpty(text) && !(label + " " + detail).Contains(text, StringComparison.CurrentCultureIgnoreCase)) continue;
            RecoveryState state;
            if (!currentRows.TryGetValue(uid, out var now)) state = RecoveryState.Deleted;
            else
            {
                var same = Signature(backup, table, columns, row) == Signature(current, table, columns, now)
                           && backupChildren.GetValueOrDefault(row.Long(KeyOf(table)) ?? -1, string.Empty)
                           == currentChildren.GetValueOrDefault(now.Long(KeyOf(table)) ?? -1, string.Empty);
                state = same ? RecoveryState.Same : RecoveryState.Changed;
            }

            result.Add(new RecoverableRecord(kind, uid, label, detail, state));
        }

        return result.OrderBy(r => r.State switch { RecoveryState.Deleted => 0, RecoveryState.Changed => 1, _ => 2 })
            .ThenBy(r => r.Label, StringComparer.CurrentCultureIgnoreCase).Take(ListLimit).ToList();
    }

    private static string KeyOf(TableDef table) => table.LocalKeyColumn ?? "ID";

    /// <summary>The record's label and the line under it (where it is).</summary>
    private static (string Label, string Detail) Describe(Source side, RecoveryKind kind, Row row) => kind switch
    {
        RecoveryKind.Site => (row.Text("SiteName") ?? "(no name)",
            string.Join(", ", new[] { row.Text("City"), row.Text("State") }.Where(p => !string.IsNullOrWhiteSpace(p)))),
        RecoveryKind.Unit => (UnitLabel(row), row.Long("SiteID") is { } site ? side.LabelOf("Sites", site) ?? string.Empty : string.Empty),
        _ => (TestLabel(row), row.Long("UnitID") is { } unit ? UnitWhere(side, unit) : string.Empty)
    };

    /// <summary>"CT · GE Revolution · SN 1, North Clinic".</summary>
    private static string UnitWhere(Source side, long unitId)
    {
        var unit = side.LabelOf("Units", unitId) ?? string.Empty;
        var site = side.Rows("Units", "ID = $id", ("$id", unitId)).FirstOrDefault()?.Long("SiteID") is { } siteId ? side.LabelOf("Sites", siteId) : null;
        return string.IsNullOrEmpty(site) ? unit : $"{unit}, {site}";
    }

    // ------------------------------------------------------------------ comparing

    /// <summary>The columns that hold a record's content and are in both databases (not its local key, Uid, local-only, derived or version columns).</summary>
    private static List<ColumnDef> ContentColumns(TableDef table, Source a, Source b) =>
        table.Columns.Where(c => c.Kind is ColumnKind.Synced or ColumnKind.Link or ColumnKind.EmbeddedLink or ColumnKind.Path or ColumnKind.JsonPaths)
            .Where(c => !string.Equals(c.Name, table.VersionColumn, StringComparison.OrdinalIgnoreCase))
            .Where(c => !(table.IsChild && string.Equals(c.Name, table.ParentColumn, StringComparison.OrdinalIgnoreCase)))
            .Where(c => a.Has(table.Name, c.Name) && b.Has(table.Name, c.Name))
            .ToList();

    /// <summary>A value for comparing: a link as the Uid of the row it names (local IDs differ between databases), else its text.</summary>
    private static string? CompareValue(Source side, ColumnDef column, object? value)
    {
        if (column.Kind != ColumnKind.Link || value is null) return ValueText(value);
        var id = Convert.ToInt64(value, CultureInfo.InvariantCulture);
        return side.UidOf(column.Target!, id) ?? "#" + id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A value for people: a link as the name of the row it names, long text cut to 200 characters.</summary>
    private static string? DisplayValue(Source side, ColumnDef column, object? value)
    {
        if (value is null) return null;
        if (column.Kind == ColumnKind.Link)
            return side.LabelOf(column.Target!, Convert.ToInt64(value, CultureInfo.InvariantCulture)) ?? "(not in this database)";
        var text = ValueText(value) ?? string.Empty;
        return text.Length > 200 ? text[..200] + "…" : text;
    }

    private static string Signature(Source side, TableDef table, IReadOnlyList<ColumnDef> columns, Row row) =>
        string.Join("\u001f", columns.Select(c => CompareValue(side, c, row.Get(c.Name)) ?? "\u0000"));

    /// <summary>For each record of <paramref name="table"/>, the content of its aggregate children (a test's results) in sort order.</summary>
    private static Dictionary<long, string> ChildSignatures(Source side, Source other, TableDef table)
    {
        var result = new Dictionary<long, StringBuilder>();
        foreach (var child in SyncSchema.ChildrenOf(table.Name))
        {
            if (!side.Has(child.Name) || !other.Has(child.Name) || child.ParentColumn is not { } parent) continue;
            var columns = ContentColumns(child, side, other);
            var rows = side.Rows(child.Name, "1 = 1");
            foreach (var group in rows.GroupBy(r => r.Long(parent) ?? -1))
            {
                if (!result.TryGetValue(group.Key, out var text)) result[group.Key] = text = new StringBuilder();
                text.Append(child.Name).Append('\u001e');
                foreach (var signature in group.Select(r => Signature(side, child, columns, r)).Order(StringComparer.Ordinal))
                    text.Append(signature).Append('\u001d');
            }
        }

        return result.ToDictionary(p => p.Key, p => p.Value.ToString());
    }

    /// <summary>
    /// The backup's record <paramref name="uid"/> of <paramref name="kind"/> against the current database: every content field
    /// side by side, a row per kind of child (results, test equipment) with their counts, what a restore of a deleted record
    /// brings with it, and why it cannot be restored (a signed test, a parent or name that is missing or taken).
    /// </summary>
    public static RecoveryComparison Compare(string backupPath, RecoveryKind kind, string uid, DatabaseKey? backupKey = null)
    {
        ClientAccess.EnsureAdministrator(Refusal);
        using var backup = OpenBackup(backupPath, backupKey);
        using var current = Source.OpenCurrent();
        return Compare(backup, current, Def(kind), uid);
    }

    private static RecoveryComparison Compare(Source backup, Source current, KindDef def, string uid)
    {
        var table = Table(def.Table);
        if (!backup.Has(table.Name, SyncSchema.UidColumn)) throw new InvalidOperationException(OldBackup);
        var row = backup.RowByUid(table.Name, uid) ?? throw new InvalidOperationException($"The backup has no such {def.Noun}.");
        var now = current.RowByUid(table.Name, uid);
        var columns = ContentColumns(table, backup, current);

        var fields = columns.Select(c => new RecoveryField(c.Name, FieldLabel(c.Name, c.Kind == ColumnKind.Link), DisplayValue(backup, c, row.Get(c.Name)),
                now is null ? null : DisplayValue(current, c, now.Get(c.Name))))
            .ToList();
        // A link that reads the same but names another record (or a text that differs only in a way the display hides) still differs.
        for (var i = 0; i < fields.Count; i++)
            if (now is not null && !fields[i].Differs && CompareValue(backup, columns[i], row.Get(columns[i].Name)) != CompareValue(current, columns[i], now.Get(columns[i].Name)))
                fields[i] = fields[i] with { Current = fields[i].Current + " (another record)" };

        var key = KeyOf(table);
        foreach (var child in SyncSchema.ChildrenOf(table.Name))
        {
            if (!backup.Has(child.Name) || !current.Has(child.Name) || child.ParentColumn is not { } parent) continue;
            var childColumns = ContentColumns(child, backup, current);
            var mine = backup.Rows(child.Name, $"{parent} = $id", ("$id", row.Long(key)));
            var theirs = now is null ? [] : current.Rows(child.Name, $"{parent} = $id", ("$id", now.Long(key)));
            var same = mine.Select(r => Signature(backup, child, childColumns, r)).Order(StringComparer.Ordinal)
                .SequenceEqual(theirs.Select(r => Signature(current, child, childColumns, r)).Order(StringComparer.Ordinal));
            var label = FieldLabel(child.Name);
            var backupText = Rows(mine.Count);
            var currentText = now is null ? null : Rows(theirs.Count);
            if (now is not null && !same && backupText == currentText) currentText += " (different values)";
            fields.Add(new RecoveryField(child.Name, label, backupText, currentText));
        }

        var (label0, detail) = Describe(backup, def.Kind, row);
        var state = now is null ? RecoveryState.Deleted : fields.Any(f => f.Differs) ? RecoveryState.Changed : RecoveryState.Same;
        var record = new RecoverableRecord(def.Kind, uid, label0, detail, state);
        var brings = now is null ? Brings(backup, current, def, row) : [];
        var refusal = Refuse(backup, current, def, table, row, now);
        return new RecoveryComparison(record, fields, brings, refusal, CurrentSignature(current, table, columns, now));
    }

    private static string Rows(int count) => count.Plural("row");

    /// <summary>What the current record holds now (empty when it is gone), so the restore can see it changed meanwhile.</summary>
    private static string CurrentSignature(Source current, TableDef table, IReadOnlyList<ColumnDef> columns, Row? now)
    {
        if (now is null) return string.Empty;
        var text = new StringBuilder(Signature(current, table, columns, now));
        foreach (var child in SyncSchema.ChildrenOf(table.Name))
        {
            if (!current.Has(child.Name) || child.ParentColumn is not { } parent) continue;
            var childColumns = child.Columns.Where(c => c.Kind != ColumnKind.LocalKey && current.Has(child.Name, c.Name)).ToList();
            foreach (var signature in current.Rows(child.Name, $"{parent} = $id", ("$id", now.Long(KeyOf(table))))
                         .Select(r => string.Join("\u001f", childColumns.Select(c => ValueText(r.Get(c.Name)) ?? "\u0000"))).Order(StringComparer.Ordinal))
                text.Append('\u001e').Append(signature);
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>"14 tests", "2 follow-ups": the backup's records that went with a deleted record and are not in the current database.</summary>
    private static List<string> Brings(Source backup, Source current, KindDef def, Row row)
    {
        var counts = new List<(string One, string Many, int Count)>();
        void Walk(Dependent[] dependents, string table, Row parent)
        {
            var id = parent.Long(KeyOf(Table(table)));
            foreach (var dependent in dependents)
            {
                var missing = backup.Rows(dependent.Table, $"{dependent.LinkColumn} = $id", ("$id", id))
                    .Where(r => r.Text(SyncSchema.UidColumn) is not { } uid || current.IdOf(dependent.Table, uid) is null).ToList();
                if (missing.Count == 0) continue;
                var at = counts.FindIndex(c => c.One == dependent.One);
                if (at < 0) counts.Add((dependent.One, dependent.Many, missing.Count));
                else counts[at] = counts[at] with { Count = counts[at].Count + missing.Count };
                foreach (var child in missing) Walk(dependent.Then, dependent.Table, child);
            }
        }

        Walk(def.Dependents, def.Table, row);
        return counts.Select(c => c.Count == 1 ? $"1 {c.One}" : $"{c.Count.ToString(CultureInfo.CurrentCulture)} {c.Many}").ToList();
    }

    /// <summary>Why the record cannot be restored now, or null.</summary>
    private static string? Refuse(Source backup, Source current, KindDef def, TableDef table, Row row, Row? now)
    {
        if (now is not null)
        {
            // A signed test is the permanent record of what was measured: it is amended, never replaced.
            if (table.LockPredicate is { } locked
                && current.Scalar($"SELECT COUNT(*) FROM {table.Name} WHERE {SyncSchema.UidColumn} = $uid AND ({locked})", ("$uid", now.Text(SyncSchema.UidColumn))) > 0)
                return $"This {def.Noun} is signed in the current database, so it can't be replaced. Amend it instead.";
            return null;
        }

        // A deleted record needs its parent (a unit's site, a test's unit) and a name no other record took meanwhile.
        foreach (var column in table.Columns.Where(c => c is { Kind: ColumnKind.Link, Optional: false } && backup.Has(table.Name, c.Name)))
        {
            if (row.Long(column.Name) is not { } id) continue;
            if (backup.UidOf(column.Target!, id) is not { } parentUid || current.IdOf(column.Target!, parentUid) is null)
                return MissingParent(column.Target!);
        }

        return NameTaken(backup, current, table, row);
    }

    internal static string MissingParent(string table) => table switch
    {
        "Sites" => "Its site is not in the current database. Recover the site first.",
        "Units" => "Its unit is not in the current database. Recover the unit first.",
        "TestSessions" => "Its test is not in the current database. Recover the test first.",
        _ => $"It names a {FieldLabel(table).ToLowerInvariant()} record that is not in the current database."
    };

    /// <summary>The refusal when another current record already has the record's natural key (a site's name, a unit's serial number).</summary>
    private static string? NameTaken(Source backup, Source current, TableDef table, Row row)
    {
        if (table.NaturalKey is not { Count: > 0 } natural) return null;
        var plain = natural.Where(n => table.Column(n) is { Kind: not ColumnKind.Link }).ToList();
        if (plain.Count != natural.Count || plain.Any(n => row.Get(n) is null || !current.Has(table.Name, n))) return null;
        var where = string.Join(" AND ", plain.Select((n, i) => $"{n} = $k{i.ToString(CultureInfo.InvariantCulture)}"));
        var parameters = plain.Select((n, i) => ($"$k{i.ToString(CultureInfo.InvariantCulture)}", row.Get(n))).ToArray();
        if (current.Scalar($"SELECT COUNT(*) FROM {table.Name} WHERE {where}", parameters) == 0) return null;
        var values = string.Join(", ", plain.Select(n => row.Text(n)));
        return $"Another record in the current database has the same {string.Join(" and ", plain.Select(n => FieldLabel(n).ToLowerInvariant()))} ({values}). Rename it first.";
    }
}
