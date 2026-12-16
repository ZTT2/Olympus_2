using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>A file on a record (photo, service report, saved email): its name, size and when it was added. The bytes are read when opened.</summary>
public sealed record RecordAttachment(int Id, string FileName, long SizeBytes, DateTime AddedDate, string? AddedBy)
{
    /// <summary>"service report.pdf · 1.2 MB".</summary>
    public string Text => $"{FileName} · {Messages.MessageAttachment.SizeText(SizeBytes)}";

    /// <summary>A picture (by its extension): shown as a thumbnail where the record shows its files.</summary>
    public bool IsImage => Services.AttachableFileTypes.Images.Contains(Path.GetExtension(FileName).TrimStart('.'), StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Photos and files on any record (shared block 1; table <c>RecordAttachments</c>, synced, staff only): a record is named by its
/// table and its sync Uid, so the link is the same on every installation and needs no translation. The file is kept inside the
/// row (BLOB, at most <see cref="SyncPayload.MaxBlobColumnBytes"/>, like message files). First user: follow-ups (FUP.12); testing,
/// Test Equipment, QC and shielding reuse it. The owner of a record calls <see cref="DeleteFor"/> when it deletes the record.
/// </summary>
public static class RecordAttachments
{
    private const string Entity = "RecordAttachment";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS RecordAttachments (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   EntityTable  TEXT NOT NULL,
                                   EntityUid  TEXT NOT NULL,
                                   FileName  TEXT NOT NULL,
                                   Data  BLOB NOT NULL,
                                   AddedDate  TEXT NOT NULL,
                                   AddedBy  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_RecordAttachments_Entity ON RecordAttachments(EntityTable, EntityUid);
                               """);
    }

    /// <summary>The synced table's name as the schema writes it; refused when it is not a synced record table.</summary>
    private static string TableOf(string table) =>
        SyncSchema.Find(table)?.Name ?? throw new ArgumentException($"'{table}' is not a record table.", nameof(table));

    /// <summary>The Uid of a record, or null when it does not exist (or has no Uid yet).</summary>
    private static string? UidOf(SqliteConnection connection, string table, int id) =>
        Db.Query(connection, $"SELECT Uid FROM \"{TableOf(table)}\" WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault();

    /// <summary>The files on the record <paramref name="table"/> #<paramref name="id"/>, oldest first (no bytes).</summary>
    public static List<RecordAttachment> For(string table, int id)
    {
        using var connection = Db.Open();
        if (UidOf(connection, table, id) is not { } uid) return new List<RecordAttachment>();
        return Db.Query(connection, """
                                    SELECT ID, FileName, length(Data), AddedDate, AddedBy FROM RecordAttachments
                                    WHERE EntityTable = $t AND EntityUid = $u ORDER BY AddedDate, ID
                                    """, Read, ("$t", TableOf(table)), ("$u", uid));
    }

    /// <summary>How many files each of the records has (records without files are left out): one read for a list.</summary>
    public static Dictionary<int, int> Counts(string table, IEnumerable<int> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return new Dictionary<int, int>();
        var name = TableOf(table);
        var idList = string.Join(",", list.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        return Db.Query($"""
                         SELECT r.ID, COUNT(*) FROM "{name}" r JOIN RecordAttachments a ON a.EntityTable = $t AND a.EntityUid = r.Uid
                         WHERE r.ID IN ({idList}) GROUP BY r.ID
                         """, r => (Id: r.Int(0) ?? 0, Count: r.Int(1) ?? 0), ("$t", name)).ToDictionary(x => x.Id, x => x.Count);
    }

    private static RecordAttachment Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Str(1) ?? string.Empty, r.GetInt64(2), r.Date(3) ?? DateTime.MinValue, r.Str(4));

    /// <summary>
    /// Adds a file to a record (audited on the attachment). Refused for a name that is not a plain file name, an empty file, a file
    /// over 10 MB, or a record that does not exist.
    /// </summary>
    public static int Add(string table, int id, string fileName, byte[] data, DateTime now)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var attachmentId = Add(transaction, table, id, fileName, data, now);
        transaction.Commit();
        return attachmentId;
    }

    /// <summary><see cref="Add(string, int, string, byte[], DateTime)"/> inside the caller's transaction, for a record saved together with its file.</summary>
    internal static int Add(SqliteTransaction transaction, string table, int id, string fileName, byte[] data, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        var name = fileName?.Trim() ?? string.Empty;
        if (!ClientWrites.IsAllowedAttachment(name)) throw new ArgumentException($"{fileName}: the file needs a plain file name.", nameof(fileName));
        if (data.Length == 0) throw new ArgumentException($"{name} is empty.", nameof(data));
        if (data.LongLength > SyncPayload.MaxBlobColumnBytes) throw new ArgumentException($"{name} is over 10 MB.", nameof(data));
        // Q42: a photo of a lead item is kept as a new JPEG, upright and without the camera data (place, time, device) of the original; a picture that can not be decoded is refused
        if (TableOf(table) == "LeadApronChecks" && Services.AttachableFileTypes.Images.Contains(Path.GetExtension(name).TrimStart('.'), StringComparer.OrdinalIgnoreCase))
            (data, name) = Services.Imaging.CleanPhoto.Make(data, name);
        var uid = Db.Query(transaction, $"SELECT Uid FROM \"{TableOf(table)}\" WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault()
                  ?? throw new InvalidOperationException("That record no longer exists.");
        var attachmentId = (int)Db.Insert(transaction, """
                                                      INSERT INTO RecordAttachments (EntityTable, EntityUid, FileName, Data, AddedDate, AddedBy)
                                                      VALUES ($t, $u, $f, $d, $now, $by)
                                                      """, ("$t", TableOf(table)), ("$u", uid), ("$f", name), ("$d", data), ("$now", now),
            ("$by", GlobalConfig.currentUser?.DisplayName));
        AuditTrail.Record(transaction, Entity, attachmentId.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "FileName", null,
            $"{TableOf(table)} #{id}: {name}", now);
        return attachmentId;
    }

    /// <summary>The bytes of a file, or null when it is gone.</summary>
    public static byte[]? Data(int attachmentId) =>
        Db.Query("SELECT Data FROM RecordAttachments WHERE ID = $id", r => (byte[])r.GetValue(0), ("$id", attachmentId)).FirstOrDefault();

    /// <summary>Removes a file (audited).</summary>
    public static void Delete(int attachmentId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var name = Db.Query(transaction, "SELECT FileName FROM RecordAttachments WHERE ID = $id", r => r.Str(0), ("$id", attachmentId)).FirstOrDefault()
                   ?? throw new InvalidOperationException("That file is already removed.");
        Db.Execute(transaction, "DELETE FROM RecordAttachments WHERE ID = $id", ("$id", attachmentId));
        AuditTrail.Record(transaction, Entity, attachmentId.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "FileName", name, null);
        transaction.Commit();
    }

    /// <summary>
    /// Removes the files of the records of <paramref name="table"/> that match <paramref name="where"/> (over that table's columns),
    /// inside the caller's transaction and before it deletes the records.
    /// </summary>
    public static void DeleteFor(SqliteTransaction transaction, string table, string where, params (string Name, object? Value)[] parameters)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'RecordAttachments'") == 0) return;
        var name = TableOf(table);
        Db.Execute(transaction, $"""
                                 DELETE FROM RecordAttachments WHERE EntityTable = '{name}' AND EntityUid IN (SELECT Uid FROM "{name}" WHERE {where})
                                 """, parameters);
    }

    /// <summary>Writes a file to a new temporary folder (never over a file an app may still have open) and returns its path, for opening.</summary>
    public static string WriteTemporaryCopy(RecordAttachment file, byte[] data)
    {
        var folder = Path.Combine(Path.GetTempPath(), "Olympus", "Attachments", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, Path.GetFileName(file.FileName));
        File.WriteAllBytes(path, data);
        return path;
    }
}
