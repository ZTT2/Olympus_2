using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Every table that names a site or unit follows a merge (Q72). The tables come from the sync catalogue and the database itself, so a
/// new table that links to Sites or Units fails here until a merge moves it.
/// </summary>
public sealed class MergedLinksCoverageTests
{
    /// <summary>Columns that look like a link to a site or unit and are not one a merge moves, each with the reason.</summary>
    private static readonly Dictionary<string, string> NotMoved = new(StringComparer.Ordinal)
    {
        ["AuditLog.EntityUid"] = "The history stays where it was written; AuditTrail.For reads the merged records' entries too.",
        ["BadgeReaders.SiteID"] = "A right to read badge doses stays on the site it was given for: a merge gives nobody a new right (Q45).",
        ["EngineerFixes.UnitUid"] = "What the sync service noted when the answer came in; nothing reads it. The answer shows on the unit of its follow-up, which a merge moves " +
                                    "(ExpiringLinkAppTests.After_a_merge_of_two_units_the_answer_stands_on_the_kept_unit).",
        ["LegalHolds.RecordUid"] = "A hold on one record names a test, dose report or image series, which a merge does not change; holds on a site or unit use SiteID and UnitID, which it moves (B3.28).",
        ["SimulatedStudies.SimulatedUnitID"] = "A link to SimulatedUnits, not to Units."
    };

    public static IEnumerable<TheoryDataRow<string, string>> LinkColumns() =>
        MergedLinks.Links.Select(l => new TheoryDataRow<string, string>(l.Table, l.Column));

    public static IEnumerable<TheoryDataRow<string>> TextTables() => MergedLinks.TextLinks.Select(l => new TheoryDataRow<string>(l.Table));

    [Theory]
    [MemberData(nameof(LinkColumns))]
    public void A_record_of_the_duplicate_stands_under_the_kept_record_and_is_sent_as_it_was(string table, string column)
    {
        using var database = TestDatabase.Create();
        var link = MergedLinks.Links.Single(l => l.Table == table && l.Column == column);
        var (kind, kept, other) = Pair(link.Target);
        var root = Insert(link, other);
        var rootDef = SyncSchema.Find(link.Root ?? link.Table)!;
        var before = Payload(rootDef, root.Uid);

        RecordMerges.Merge(kind, kept, other, new Dictionary<string, MergeTake>());

        Assert.Equal(kept, LinkValue(link, root.Row));
        Assert.Equal(before, Payload(rootDef, root.Uid));   // what the sync service holds, and what a signed test was hashed on
        Assert.Equal(0, Scalar("SELECT COUNT(*) FROM SyncOutbox WHERE RowUid = $u AND LocalVersion > $v", ("$u", root.Uid), ("$v", root.Version)));

        RecordMerges.Undo(kind, other);
        Assert.Equal(other, LinkValue(link, root.Row));
        Assert.Equal(before, Payload(rootDef, root.Uid));
        Assert.Equal(0, Scalar("SELECT COUNT(*) FROM SyncMergedLinks"));
    }

    [Theory]
    [MemberData(nameof(TextTables))]
    public void A_tag_comment_file_or_note_of_the_duplicate_stands_under_the_kept_record(string table)
    {
        using var database = TestDatabase.Create();
        var text = MergedLinks.TextLinks.Single(l => l.Table == table);
        var (kind, kept, other) = Pair("Units");
        var (keptUid, otherUid) = (UidOf("Units", kept), UidOf("Units", other));
        var values = new Dictionary<string, object?> { [text.KindColumn] = "Unit", [text.UidColumn] = otherUid };
        if (text.IdColumn is { } id) values[id] = other.ToString(CultureInfo.InvariantCulture);
        var row = InsertRow(table, values);
        var uid = ScalarText($"SELECT Uid FROM {table} WHERE rowid = {row}");
        var before = Payload(SyncSchema.Find(table)!, uid);

        RecordMerges.Merge(kind, kept, other, new Dictionary<string, MergeTake>());
        Assert.Equal(keptUid, ScalarText($"SELECT {text.UidColumn} FROM {table} WHERE rowid = {row}"));
        if (text.IdColumn is { } idColumn) Assert.Equal(kept, Scalar($"SELECT CAST({idColumn} AS INTEGER) FROM {table} WHERE rowid = {row}"));
        Assert.Equal(before, Payload(SyncSchema.Find(table)!, uid));

        RecordMerges.Undo(kind, other);
        Assert.Equal(otherUid, ScalarText($"SELECT {text.UidColumn} FROM {table} WHERE rowid = {row}"));
    }

    [Fact]
    public void Every_column_that_names_a_site_or_unit_is_moved_by_a_merge_or_listed_with_a_reason()
    {
        using var database = TestDatabase.Create();
        CalendarTaskRepository.EnsureTables();
        using var connection = Db.Open();
        var handled = MergedLinks.Links.Select(l => l.ToString()).Concat(MergedLinks.TextLinks.Select(l => $"{l.Table}.{l.UidColumn}"))
            .Concat(["Units.MergedIntoID", "Sites.MergedIntoID"]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();
        foreach (var table in Db.Query(connection, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE 'Sync%'", r => r.GetString(0)))
        {
            var keys = Db.Query(connection, $"SELECT \"from\", \"table\" FROM pragma_foreign_key_list('{table}')", r => (Column: r.GetString(0), Target: r.GetString(1)))
                .Where(k => k.Target is "Sites" or "Units").Select(k => k.Column).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var column in Db.Query(connection, $"SELECT name FROM pragma_table_info('{table}')", r => r.GetString(0)))
            {
                var named = column.EndsWith("UnitID", StringComparison.OrdinalIgnoreCase) || column.EndsWith("SiteID", StringComparison.OrdinalIgnoreCase)
                                                                                         || column.EndsWith("UnitUid", StringComparison.OrdinalIgnoreCase)
                                                                                         || column.EndsWith("SiteUid", StringComparison.OrdinalIgnoreCase)
                                                                                         || column is "EntityUid" or "RecordUid";
                if ((named || keys.Contains(column)) && !handled.Contains($"{table}.{column}") && !NotMoved.ContainsKey($"{table}.{column}")) missing.Add($"{table}.{column}");
            }
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void Every_kind_of_record_has_words_of_its_own_in_the_merge_dialog() =>
        Assert.DoesNotContain(MergedLinks.Links.Select(l => l.Table).Distinct(), t => MergeLabels.Order(MergeLabels.Of(t)) == int.MaxValue);

    // ------------------------------------------------------------------ fixture

    private static (MergeKind Kind, int Kept, int Other) Pair(string target)
    {
        CalendarTaskRepository.EnsureTables();
        var site = (int)InsertRow("Sites", new Dictionary<string, object?> { ["SiteName"] = "North Clinic", ["Shortcode"] = "NC" });
        if (target == "Sites") return (MergeKind.Site, site, (int)InsertRow("Sites", new Dictionary<string, object?> { ["SiteName"] = "N. Clinic", ["Shortcode"] = "NCL" }));
        int Unit(string serial) => (int)InsertRow("Units", new Dictionary<string, object?> { ["SiteID"] = site, ["Modality"] = "CT", ["SerialNumber"] = serial, ["Make"] = "GE", ["Model"] = "Revolution" });
        return (MergeKind.Unit, Unit("CT-1"), Unit("CT-01"));
    }

    private static (long Row, string Uid, long Version) Insert(MergeLink link, int target)
    {
        var values = new Dictionary<string, object?> { [link.Column] = target };
        string uid;
        long row;
        if (link.Root is { } root)
        {
            var parent = InsertRow(root, new Dictionary<string, object?>());
            uid = ScalarText($"SELECT Uid FROM {root} WHERE rowid = {parent}");
            values[link.ParentColumn!] = Scalar($"SELECT {SyncSchema.Find(root)!.LocalKeyColumn ?? "rowid"} FROM {root} WHERE rowid = {parent}");
            row = InsertRow(link.Table, values);
        }
        else
        {
            if (link.Table == "UnitMapMarkers")
                values["FloorMapID"] = InsertRow("SiteFloorMaps", new Dictionary<string, object?> { ["SiteID"] = Scalar("SELECT SiteID FROM Units WHERE ID = $id", ("$id", target)) });
            row = InsertRow(link.Table, values);
            uid = ScalarText($"SELECT Uid FROM {link.Table} WHERE rowid = {row}");
        }

        return (row, uid, Scalar("SELECT IFNULL(MAX(LocalVersion), 0) FROM SyncOutbox WHERE RowUid = $u", ("$u", uid)));
    }

    /// <summary>A row with <paramref name="values"/> and a neutral value in every other column that may not be empty; returns its rowid.</summary>
    private static long InsertRow(string table, Dictionary<string, object?> values)
    {
        using var connection = Db.Open();
        foreach (var (name, type) in Db.Query(connection, $"SELECT name, type FROM pragma_table_info('{table}') WHERE \"notnull\" = 1 AND dflt_value IS NULL AND NOT (pk > 0 AND type = 'INTEGER')",
                     r => (r.GetString(0), r.GetString(1).ToUpperInvariant())))
            if (!values.ContainsKey(name))
                values[name] = name.EndsWith("Json", StringComparison.Ordinal) ? "{}" : name.EndsWith("Date", StringComparison.Ordinal) || name.EndsWith("At", StringComparison.Ordinal) ? "2026-01-02T00:00:00"
                    : type.Contains("INT", StringComparison.Ordinal) || type.Contains("REAL", StringComparison.Ordinal) ? 1 : name == "Uid" ? Guid.NewGuid().ToString("D") : "x";
        var columns = values.Keys.ToList();
        Db.Execute(connection, $"INSERT INTO {table} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", columns.Select((_, i) => $"$p{i}"))})",
            columns.Select((c, i) => ($"$p{i}", values[c])).ToArray());
        return Db.Query(connection, "SELECT last_insert_rowid()", r => r.GetInt64(0))[0];
    }

    private static long LinkValue(MergeLink link, long row) => Scalar($"SELECT CAST({link.Column} AS INTEGER) FROM {link.Table} WHERE rowid = {row}");

    private static string Payload(TableDef table, string uid)
    {
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        return SyncPayload.Canonical(new SyncTranslator(transaction, "Assets").Read(table, uid));
    }

    private static string UidOf(string table, int id) => ScalarText($"SELECT Uid FROM {table} WHERE ID = {id}");

    private static long Scalar(string sql, params (string, object?)[] parameters)
    {
        using var connection = Db.Open();
        return Db.ScalarLong(connection, sql, parameters);
    }

    private static string ScalarText(string sql)
    {
        using var connection = Db.Open();
        return Db.Query(connection, sql, r => r.GetString(0))[0];
    }
}
