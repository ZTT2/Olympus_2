using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Models.Records;

/// <summary>One tag as an owner (a board, a library) defines it: a name and one of the status pill tones.</summary>
public sealed record TagDefinition(string Name, string Tone)
{
    public override string ToString() => Name;
}

/// <summary>
/// Tags on any record (shared block #3; Boards task labels are the first user). A record is named the way the audit trail names
/// it: an entity name from <see cref="SyncSchema.AuditEntities"/> and the row ID, with the row's Uid beside it so the tag syncs.
/// The tag names live in <c>RecordTags</c>, one row a tag; which tags exist and their tones are the owner's business
/// (<see cref="TagPalette"/> stores them as text).
/// </summary>
public static class RecordTags
{
    public const string Table = "RecordTags";

    /// <summary>The most tags one record keeps.</summary>
    public const int MaxTags = 20;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS RecordTags (
                                   ID INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Entity TEXT NOT NULL,
                                   EntityID TEXT NOT NULL,
                                   EntityUid TEXT,
                                   Tag TEXT NOT NULL,
                                   CreatedAt TEXT
                               )
                               """);
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_RecordTags_Entity ON RecordTags(Entity, EntityID)");
    }

    /// <summary>The SQL that gives a record's tags joined with ";" (for a SELECT list); <paramref name="idSql"/> is the row ID expression.</summary>
    public static string TagsSql(string entity, string idSql) =>
        $"(SELECT group_concat(rt.Tag, ';') FROM RecordTags rt WHERE rt.Entity = '{entity.Replace("'", "''")}' AND rt.EntityID = CAST({idSql} AS TEXT))";

    /// <summary>The tags of one record, in the order they were added.</summary>
    public static List<string> Get(string entity, int id) =>
        Db.Query("SELECT Tag FROM RecordTags WHERE Entity = $e AND EntityID = $id ORDER BY ID", r => r.GetString(0),
            ("$e", entity), ("$id", Key(id)));

    /// <summary>The tags of every record of <paramref name="entity"/>, by record ID, each in the order added (one read per page load).</summary>
    public static Dictionary<int, List<string>> AllOf(string entity)
    {
        var tags = new Dictionary<int, List<string>>();
        foreach (var (key, tag) in Db.Query("SELECT EntityID, Tag FROM RecordTags WHERE Entity = $e ORDER BY ID",
                     r => (r.GetString(0), r.GetString(1)), ("$e", entity)))
        {
            if (!int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) continue;
            if (!tags.TryGetValue(id, out var list)) tags[id] = list = new List<string>();
            if (!list.Contains(tag, StringComparer.CurrentCultureIgnoreCase)) list.Add(tag);
        }
        return tags;
    }

    /// <summary>The tags of one record, read inside the caller's transaction.</summary>
    public static List<string> Get(SqliteTransaction transaction, string entity, int id) =>
        Db.Query(transaction, "SELECT Tag FROM RecordTags WHERE Entity = $e AND EntityID = $id ORDER BY ID", r => r.GetString(0),
            ("$e", entity), ("$id", Key(id)));

    /// <summary>
    /// Sets the tags of one record inside the caller's write transaction (the caller checks access and records the change in
    /// its audit trail). Returns true when the set changed.
    /// </summary>
    public static bool Set(SqliteTransaction transaction, string entity, int id, IEnumerable<string> tags)
    {
        var wanted = Clean(tags);
        var current = Db.Query(transaction, "SELECT ID, Tag FROM RecordTags WHERE Entity = $e AND EntityID = $id ORDER BY ID",
            r => (Id: r.GetInt64(0), Tag: r.GetString(1)), ("$e", entity), ("$id", Key(id)));
        var changed = false;
        foreach (var row in current.Where(c => !wanted.Contains(c.Tag, StringComparer.CurrentCultureIgnoreCase)))
        {
            Db.Execute(transaction, "DELETE FROM RecordTags WHERE ID = $id", ("$id", row.Id));
            changed = true;
        }

        foreach (var tag in wanted.Where(w => !current.Any(c => string.Equals(c.Tag, w, StringComparison.CurrentCultureIgnoreCase))))
        {
            Db.Execute(transaction, $"""
                                     INSERT INTO RecordTags (Entity, EntityID, EntityUid, Tag, CreatedAt)
                                     VALUES ($e, $id, {RecordUid.Sql(transaction, entity)}, $tag, $at)
                                     """,
                ("$e", entity), ("$id", Key(id)), ("$tag", tag), ("$at", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// Replaces a record's tags in a write transaction of its own and records the change in the audit trail (field "Tags", old and
    /// new tags joined with ", "). The caller checks access first. Returns true when the set changed.
    /// </summary>
    public static bool SetAudited(string entity, int id, IEnumerable<string> tags)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Get(transaction, entity, id);
        if (!Set(transaction, entity, id, tags)) return false;
        var after = Get(transaction, entity, id);
        Audit.AuditTrail.Record(transaction, entity, Key(id), Audit.AuditTrail.Changed, "Tags", FormatInput(before), FormatInput(after));
        transaction.Commit();
        return true;
    }

    /// <summary>Tags typed in one box, split at commas ("CT, dosimetry").</summary>
    public static List<string> ParseInput(string? text) => Clean((text ?? string.Empty).Split(','));

    /// <summary>Tags as one box shows them ("CT, dosimetry").</summary>
    public static string FormatInput(IEnumerable<string> tags) => string.Join(", ", tags);

    /// <summary>Removes every tag of a record (when the record is deleted).</summary>
    public static void DeleteAll(SqliteTransaction transaction, string entity, int id) =>
        Db.Execute(transaction, "DELETE FROM RecordTags WHERE Entity = $e AND EntityID = $id", ("$e", entity), ("$id", Key(id)));

    /// <summary>Renames a tag on every record of <paramref name="entity"/>.</summary>
    public static void Rename(SqliteTransaction transaction, string entity, string from, string to) =>
        Db.Execute(transaction, "UPDATE RecordTags SET Tag = $to WHERE Entity = $e AND Tag = $from COLLATE NOCASE",
            ("$e", entity), ("$from", from), ("$to", to));

    /// <summary>The distinct tag names, trimmed, without separators, at most <see cref="MaxTags"/>.</summary>
    public static List<string> Clean(IEnumerable<string> tags) =>
        tags.Select(t => (t ?? string.Empty).Replace(";", ",").Trim()).Where(t => t.Length > 0)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).Take(MaxTags).ToList();

    /// <summary>Tag names from the joined text <see cref="TagsSql"/> gives.</summary>
    public static List<string> Split(string? joined) =>
        string.IsNullOrWhiteSpace(joined) ? new List<string>() : Clean(joined.Split(';'));

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// The Uid of a record named by entity and row ID, for the shared record blocks (tags, comments). Like the audit trail, the table
/// comes from the fixed catalogue, never from the caller, and a database without the Uid column gives NULL.
/// </summary>
public static class RecordUid
{
    /// <summary>A SQL expression for the Uid of the row whose ID is the parameter <c>$id</c> (text), or NULL.</summary>
    public static string Sql(SqliteTransaction transaction, string entity)
    {
        if (SyncSchema.AuditEntityTable(entity) is not { } table) return "NULL";
        return Db.HasColumn(transaction.Connection!, table, SyncSchema.UidColumn)
            ? $"(SELECT Uid FROM {table} WHERE ID = CAST($id AS INTEGER))"
            : "NULL";
    }
}

/// <summary>
/// An owner's tag definitions stored as text ("Urgent=Bad;Parts=Warn"). The tones are the status pill tones, so tags add no
/// colour of their own. A NULL text (never set) gives the owner's starter set.
/// </summary>
public static class TagPalette
{
    /// <summary>The pill tones a tag can take, with the words an editor shows.</summary>
    public static IReadOnlyList<(string Tone, string Text)> Tones { get; } = new[]
    {
        ("Neutral", "Grey"), ("Info", "Blue"), ("Ok", "Green"), ("Warn", "Amber"), ("Bad", "Red"),
    };

    public const int MaxNameLength = 30;

    public static string ToneText(string tone) => Tones.FirstOrDefault(t => t.Tone == tone).Text ?? "Grey";

    public static List<TagDefinition> Parse(string? stored, IEnumerable<TagDefinition> starter)
    {
        if (stored is null) return starter.ToList();
        var tags = new List<TagDefinition>();
        foreach (var part in stored.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var pieces = part.Split('=', 2);
            var name = pieces[0].Trim();
            if (name.Length == 0 || tags.Any(l => string.Equals(l.Name, name, StringComparison.CurrentCultureIgnoreCase))) continue;
            var tone = pieces.Length > 1 && Tones.Any(t => t.Tone == pieces[1].Trim()) ? pieces[1].Trim() : "Neutral";
            tags.Add(new TagDefinition(name, tone));
        }

        return tags;
    }

    /// <summary>The stored text ("" for none, which is not the same as never set).</summary>
    public static string Format(IEnumerable<TagDefinition> tags) =>
        string.Join(";", tags.Where(l => !string.IsNullOrWhiteSpace(l.Name))
            .Select(l => $"{l.Name.Replace(";", ",").Replace("=", "-").Trim()}={l.Tone}"));

    /// <summary>The tone of tag <paramref name="name"/>; Neutral for a tag the owner no longer defines.</summary>
    public static string ToneOf(IEnumerable<TagDefinition> definitions, string name) =>
        definitions.FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.CurrentCultureIgnoreCase))?.Tone ?? "Neutral";

    /// <summary>The sentence that says what is wrong with a set of definitions; null when it is fine.</summary>
    public static string? Validate(IReadOnlyList<TagDefinition> tags)
    {
        if (tags.Any(l => string.IsNullOrWhiteSpace(l.Name))) return "Give every label a name.";
        if (tags.Any(l => l.Name.Trim().Length > MaxNameLength)) return $"A label name can have at most {MaxNameLength} characters.";
        var twice = tags.GroupBy(l => l.Name.Trim(), StringComparer.CurrentCultureIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        return twice is null ? null : $"Two labels are named \"{twice.Key}\".";
    }
}
