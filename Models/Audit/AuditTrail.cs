using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Models.Audit;

/// <summary>One recorded change: who changed which field of which record, when, and the old and new values.</summary>
public sealed record AuditEntry(
    long Id,
    DateTime At,
    string UserName,
    string Entity,
    string EntityId,
    string Action,
    string? Field,
    string? OldValue,
    string? NewValue)
{
    public string Summary => Field is null
        ? Action
        : $"{Field}: {OldValue ?? "(blank)"} → {NewValue ?? "(blank)"}";
}

/// <summary>
/// An append-only record of changes to units, sessions, results, limits and users. Rows are written in the
/// same transaction as the change they describe, so a change can't be saved without its audit entry.
/// Nothing in the app edits or deletes audit rows.
/// </summary>
public static class AuditTrail
{
    public const string Created = "Created";
    public const string Changed = "Changed";
    public const string Deleted = "Deleted";
    public const string Signed = "Signed";
    public const string Amended = "Amended";

    /// <summary>The database was replaced by a backup (written into the restored database, WP-03d).</summary>
    public const string Restored = "Restored";

    /// <summary>A stored value the program changed to fix a calculation error (e.g. A14-21), not a user's edit.</summary>
    public const string Corrected = "Corrected";

    /// <summary>A change from a sync file was written as an edit of the account that applied the file (B5.25); its new value names the file and who the file says made it.</summary>
    public const string SyncFileApplied = "Sync file applied";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS AuditLog (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   At  TEXT NOT NULL,
                                   UserName  TEXT NOT NULL,
                                   Entity  TEXT NOT NULL,
                                   EntityID  TEXT NOT NULL,
                                   Action  TEXT NOT NULL,
                                   Field  TEXT,
                                   OldValue  TEXT,
                                   NewValue  TEXT);
                               """);
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_AuditLog_Entity ON AuditLog(Entity, EntityID)");
        // The Uid of the record the entry is about (design OLY-19 §4.3); older entries are filled by SyncStore.
        Db.EnsureColumns(connection, "AuditLog", ("EntityUid", "TEXT"));
        // B5.23: the hash chain; local to this database, never synced (the wire columns are fixed in SyncSchema).
        Db.EnsureColumns(connection, "AuditLog", ("Hash", "TEXT"));
        AuditChain.EnsureStarted(connection);
    }

    /// <summary>The signed-in account confirmed the signature that was written in the same transaction (Q33).</summary>
    public const string Confirmed = "Confirmed";

    /// <summary>The field of a <see cref="Confirmed"/> entry; its new value is one of <see cref="ConfirmationMethods"/>.</summary>
    public const string ConfirmationField = "Confirmation";

    /// <summary>The ways to confirm a signature. Nothing else is written, so typed text can never look like a method.</summary>
    public static readonly IReadOnlyList<string> ConfirmationMethods = [WindowsHelloMethod, PasswordMethod];
    public const string WindowsHelloMethod = "Windows Hello";
    public const string PasswordMethod = "password";

    /// <summary>Writes how the signed-in account confirmed a signature, as an entry of its own by that account; nothing without a method.</summary>
    /// <exception cref="ArgumentException">The method is not one of <see cref="ConfirmationMethods"/>.</exception>
    /// <exception cref="UnauthorizedAccessException">Nobody is signed in.</exception>
    public static void RecordConfirmation(SqliteTransaction transaction, string entity, string entityId, string? method, DateTime? at = null)
    {
        if (method is null) return;
        if (!ConfirmationMethods.Contains(method)) throw new ArgumentException("This is not a way to confirm a signature.", nameof(method));
        if (GlobalConfig.currentUser is null) throw new UnauthorizedAccessException("Sign in to confirm a signature.");
        Record(transaction, entity, entityId, Confirmed, ConfirmationField, null, method, at);
    }

    /// <summary>The name recorded against changes: the signed-in account, or a fixed label when none is signed in.</summary>
    public static string CurrentUserName => NameOf(GlobalConfig.currentUser);

    /// <summary>The name recorded against changes made for <paramref name="user"/> (work that captured its account earlier), or the fixed label for nobody.</summary>
    public static string NameOf(User? user) => user?.Username ?? "(not signed in)";

    /// <summary>
    /// How audit text names a unit: its serial number, never its local row ID (IDs differ between installations).
    /// </summary>
    public static string UnitLabel(SqliteTransaction transaction, int unitId)
    {
        var serial = Db.Query(transaction, "SELECT SerialNumber FROM Units WHERE ID = $id", r => r.Str(0), ("$id", unitId));
        return serial is [{ Length: > 0 } sn, ..] ? $"S/N {sn}" : "(unit no longer exists)";
    }

    /// <summary>
    /// Raised after each entry is written, on the writer's thread and before its transaction commits: the shell's bell reads
    /// again a few seconds later (SHL-03). Handlers must be quick and must not touch the database.
    /// </summary>
    public static event Action? EntryWritten;

    /// <summary>Writes one entry inside the caller's transaction.</summary>
    public static void Record(SqliteTransaction transaction, string entity, string entityId, string action,
        string? field = null, string? oldValue = null, string? newValue = null, DateTime? at = null, string? user = null)
    {
        var parameters = new (string Name, object? Value)[]
        {
            ("$at", (at ?? DateTime.UtcNow).ToString("O")), ("$user", user ?? CurrentUserName),
            ("$entity", entity), ("$id", entityId), ("$action", action), ("$field", field),
            ("$old", oldValue), ("$new", newValue)
        };
        const string Plain = """
                             INSERT INTO AuditLog (At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue)
                             VALUES ($at, $user, $entity, $id, $action, $field, $old, $new)
                             """;
        // The entry also names the record by Uid when the entity is a catalogue table that has one. The table
        // comes from the fixed catalogue, never from the caller. A missing table or column (a database not yet
        // upgraded) fails before anything is written, so the entry is then written without the Uid.
        if (SyncSchema.AuditEntityTable(entity) is { } table)
        {
            try
            {
                Db.Execute(transaction, $"""
                                         INSERT INTO AuditLog (At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue, EntityUid)
                                         VALUES ($at, $user, $entity, $id, $action, $field, $old, $new,
                                                 (SELECT Uid FROM {table} WHERE ID = CAST($id AS INTEGER) AND CAST(CAST($id AS INTEGER) AS TEXT) = $id))
                                         """, parameters);
                AuditChain.Seal(transaction);
                EntryWritten?.Invoke();
                return;
            }
            catch (SqliteException e) when (e.Message.Contains("no such", StringComparison.OrdinalIgnoreCase))
            {
                // fall through to the plain insert
            }
        }

        Db.Execute(transaction, Plain, parameters);
        AuditChain.Seal(transaction);
        EntryWritten?.Invoke();
    }

    /// <summary>
    /// Writes one entry per field whose value differs. Blank and null count as the same value, so a
    /// field cleared from "" to null isn't logged as a change.
    /// </summary>
    public static int RecordChanges(SqliteTransaction transaction, string entity, string entityId,
        IEnumerable<(string Field, string? Before, string? After)> fields, DateTime? at = null, string? user = null)
    {
        var written = 0;
        foreach (var (field, before, after) in fields)
        {
            if (string.IsNullOrEmpty(before) && string.IsNullOrEmpty(after)) continue;
            if (string.Equals(before, after, StringComparison.Ordinal)) continue;
            Record(transaction, entity, entityId, Changed, field, before, after, at, user);
            written++;
        }

        return written;
    }

    /// <summary>Every entry for one record, newest first; a site's or unit's with the history of the duplicates merged into it (Q72).</summary>
    public static List<AuditEntry> For(string entity, string entityId)
    {
        using var connection = Db.Open();
        var merged = entity is "Site" or "Unit" && int.TryParse(entityId, System.Globalization.CultureInfo.InvariantCulture, out var id)
            ? MergedLinks.MergedInto(connection, SyncSchema.AuditEntityTable(entity)!, id)
            : [];
        // Row IDs from the database, never text from outside, so they are safe inside the SQL.
        var also = string.Concat(merged.Select(m => $", '{m.ToString(System.Globalization.CultureInfo.InvariantCulture)}'"));
        return Db.Query(connection, $"""
                 SELECT ID, At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue
                 FROM AuditLog WHERE Entity = $e AND EntityID IN ($id{also}) AND {Money.PriceAccess.AuditFilter()} ORDER BY ID DESC
                 """, Read, ("$e", entity), ("$id", entityId));
    }

    /// <summary>
    /// Every entry of a test session and of its results (entity <c>TestResult</c>, id <c>{session}/{test}</c>), oldest first: what
    /// the amendment diff is rebuilt from. The id range keeps the (Entity, EntityID) index in use.
    /// </summary>
    public static List<AuditEntry> ForTestSession(int sessionId)
    {
        var id = sessionId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Db.Query("""
                        SELECT ID, At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue
                        FROM AuditLog
                        WHERE (Entity = 'TestSession' AND EntityID = $id)
                           OR (Entity = 'TestResult' AND EntityID >= $from AND EntityID < $to)
                        ORDER BY ID
                        """, Read, ("$id", id), ("$from", id + "/"), ("$to", id + "0"));
    }

    /// <summary>
    /// How many result entries written with this session's amendments lost their record link: an amendment synced from another
    /// installation names its results by that installation's session ID, which arrives empty (only catalogue entities carry a Uid).
    /// </summary>
    public static long UnlinkedResultChanges(int sessionId)
    {
        using var connection = Db.Open();
        return Db.ScalarLong(connection, """
                      SELECT COUNT(*) FROM AuditLog
                      WHERE Entity = 'TestResult' AND EntityID = ''
                        AND At IN (SELECT At FROM AuditLog WHERE Entity = 'TestSession' AND EntityID = $id AND Action = 'Amended')
                      """, ("$id", sessionId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>The newest entries across the whole database (for the admin view), newest first.</summary>
    public static List<AuditEntry> Recent(int limit = 500) =>
        Db.Query($"""
                 SELECT ID, At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue
                 FROM AuditLog WHERE {Money.PriceAccess.AuditFilter()} ORDER BY ID DESC LIMIT $n
                 """, Read, ("$n", limit));

    /// <summary>
    /// ADM.01: every entry the same filters keep, newest first, with no page limit (the CSV export of the filtered trail).
    /// </summary>
    public static List<AuditEntry> Filtered(string? user = null, string? entity = null, DateTime? sinceUtc = null,
        IReadOnlyList<string>? terms = null) =>
        Page(null, -1, user, entity, sinceUtc, terms);   // SQLite reads LIMIT -1 as no limit

    /// <summary>
    /// One page of the whole trail for Administration › Security (ADM-05), newest first: entries older than
    /// <paramref name="beforeId"/> (null for the newest), by <paramref name="user"/> and about <paramref name="entity"/> when
    /// given, written at or after <paramref name="sinceUtc"/> when given, and containing every one of <paramref name="terms"/>
    /// (case ignored) in its user, record, action, field or values. The ID order keeps the primary key in use.
    /// </summary>
    public static List<AuditEntry> Page(long? beforeId, int limit, string? user = null, string? entity = null,
        DateTime? sinceUtc = null, IReadOnlyList<string>? terms = null)
    {
        var sql = new System.Text.StringBuilder("""
                                                SELECT ID, At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue
                                                FROM AuditLog WHERE ($before IS NULL OR ID < $before)
                                                  AND ($user IS NULL OR UserName = $user) AND ($entity IS NULL OR Entity = $entity)
                                                  AND ($since IS NULL OR At >= $since)
                                                """);
        var parameters = new List<(string, object?)>
        {
            ("$before", beforeId), ("$user", user), ("$entity", entity), ("$since", sinceUtc?.ToUniversalTime().ToString("O")), ("$n", limit)
        };
        for (var i = 0; i < (terms?.Count ?? 0); i++)
        {
            sql.Append(System.Globalization.CultureInfo.InvariantCulture,
                $" AND (UserName || ' ' || Entity || ' ' || EntityID || ' ' || Action || ' ' || IFNULL(Field, '') || ' ' || IFNULL(OldValue, '') || ' ' || IFNULL(NewValue, '')) LIKE $t{i} ESCAPE '\\'");
            parameters.Add(($"$t{i}", "%" + terms![i].Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%"));
        }

        sql.Append(" AND ").Append(Money.PriceAccess.AuditFilter()).Append(" ORDER BY ID DESC LIMIT $n");
        return Db.Query(sql.ToString(), Read, parameters.ToArray());
    }

    /// <summary>The user names and record kinds that appear in the trail, for its filter chips.</summary>
    public static (List<string> Users, List<string> Entities) Names() =>
        (Db.Query("SELECT DISTINCT UserName FROM AuditLog ORDER BY UserName", r => r.Str(0) ?? string.Empty),
         Db.Query($"SELECT DISTINCT Entity FROM AuditLog WHERE {Money.PriceAccess.AuditFilter()} ORDER BY Entity", r => r.Str(0) ?? string.Empty));

    /// <summary>
    /// The records changed at or after <paramref name="sinceUtc"/>: each distinct (entity, record id) once. Restoring a backup
    /// made at that time loses these changes (ADM-07).
    /// </summary>
    public static List<(string Entity, string EntityId)> ChangedSince(DateTime sinceUtc) =>
        Db.Query("SELECT DISTINCT Entity, EntityID FROM AuditLog WHERE At >= $since",
            r => (r.Str(0) ?? string.Empty, r.Str(1) ?? string.Empty), ("$since", sinceUtc.ToUniversalTime().ToString("O")));

    private static AuditEntry Read(SqliteDataReader r) => new(
        r.Int(0) ?? 0, r.Date(1) ?? DateTime.MinValue, r.Str(2) ?? string.Empty, r.Str(3) ?? string.Empty,
        r.Str(4) ?? string.Empty, r.Str(5) ?? string.Empty, r.Str(6), r.Str(7), r.Str(8));
}
