using System;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace Olympus_2.Data;

/// <summary>
/// Shared draft / published / retired bookkeeping for a versions table (TestSuiteVersions today, test report
/// template versions later). Table and owner column names are checked against a fixed list.
/// </summary>
public sealed class VersionedStore
{
    private static readonly string[] AllowedTables = { "TestSuiteVersions", "ReportTemplateVersions", "QcChecklistVersions" };
    private static readonly string[] AllowedOwnerColumns = { "SuiteID", "TemplateID", "ChecklistID" };

    private readonly string _table;
    private readonly string _owner;

    /// <summary>Creates the helper; throws <see cref="ArgumentException"/> for a name not on the fixed list.</summary>
    public VersionedStore(string table, string ownerColumn)
    {
        if (Array.IndexOf(AllowedTables, table) < 0) throw new ArgumentException("Unknown versions table.", nameof(table));
        if (Array.IndexOf(AllowedOwnerColumns, ownerColumn) < 0) throw new ArgumentException("Unknown owner column.", nameof(ownerColumn));
        _table = table;
        _owner = ownerColumn;
    }

    /// <summary>One more than the owner's highest published number (1 when none).</summary>
    public int? NextVersionNumber(SqliteTransaction tr, int ownerId) =>
        (int)Db.ScalarLong(tr, $"SELECT COALESCE(MAX(VersionNumber), 0) + 1 FROM {_table} WHERE {_owner} = $o", ("$o", ownerId));

    /// <summary>Turns a draft into a published version.</summary>
    public void MarkPublished(SqliteTransaction tr, int id, int versionNumber, string hash, string changeNote, string by, DateTime when) =>
        Db.Execute(tr, $"UPDATE {_table} SET State = 'Published', VersionNumber = $n, ContentHash = $h, ChangeNote = $c, PublishedDate = $w, PublishedBy = $b, ModifiedDate = $w WHERE ID = $id",
            ("$n", versionNumber), ("$h", hash), ("$c", changeNote), ("$w", when), ("$b", by), ("$id", id));

    /// <summary>Turns a published version into a retired one.</summary>
    public void MarkRetired(SqliteTransaction tr, int id, string by, DateTime when) =>
        Db.Execute(tr, $"UPDATE {_table} SET State = 'Retired', RetiredDate = $w, RetiredBy = $b, ModifiedDate = $w WHERE ID = $id",
            ("$w", when), ("$b", by), ("$id", id));

    /// <summary>Deletes the row only when it is a draft; returns whether it did.</summary>
    public bool DeleteDraft(SqliteTransaction tr, int id) =>
        Db.Execute(tr, $"DELETE FROM {_table} WHERE ID = $id AND State = 'Draft'", ("$id", id)) > 0;

    /// <summary>The row's state, or null when there is no such row.</summary>
    public string? StateOf(SqliteTransaction tr, int id) =>
        Db.Query(tr, $"SELECT State FROM {_table} WHERE ID = $id", r => r.GetString(0), ("$id", id)).FirstOrDefault();
}
