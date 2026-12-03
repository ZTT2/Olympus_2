using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>What happened when a pulled record was written (§6.3).</summary>
public enum WriteOutcome
{
    Written,

    /// <summary>A required link names a record this installation does not have: the change goes to the inbox.</summary>
    MissingParent
}

/// <summary>
/// ID translation (design OLY-19 §7) inside one transaction: a local record to its wire payload (links as Uids, children
/// in catalogue order) and a pulled payload back to local rows (Uids to local row IDs, children replaced whole). Local row
/// IDs never leave the installation. The payload read from the database is also what <c>AcceptedHash</c> hashes, so a
/// record that comes back unchanged is never pushed again (§6.2).
/// <para>
/// Column transforms (<c>ExamDate^year</c>) go through <see cref="SyncTransform"/>: the year is sent, and an installation keeps
/// its own date while the year agrees (D-1 option A). Not yet translated: file paths and JSON paths (§7, §9); their columns are
/// left out of the payload, and a push replaces only the columns it sends (§6.2), so the server keeps its value.
/// </para>
/// </summary>
internal sealed class SyncTranslator(SqliteTransaction transaction)
{
    private readonly Dictionary<string, HashSet<string>> _columns = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Links this write could not resolve yet: optional ones are stored as NULL and recorded (§7).</summary>
    public List<(string Column, string TargetTable, string TargetUid)> Unresolved { get; } = [];

    /// <summary>The required link that was missing, for the inbox's reason.</summary>
    public string? MissingUid { get; private set; }

    /// <summary>True for a column the wire carries in this build.</summary>
    public static bool IsSent(ColumnDef column) => column.Kind switch
    {
        ColumnKind.Synced => true,
        ColumnKind.Link => true,
        ColumnKind.EmbeddedLink => EmbeddedPattern.Parse(column.Rule) is { InValue: true },
        _ => false
    };

    /// <summary>
    /// An embedded link's rule (§7): <c>lead:{Table}…</c> is a value <c>lead:&lt;row ID&gt;:rest</c> sent as <c>lead:&lt;uid&gt;:rest</c>
    /// (<c>TestIssues.TestID</c>); a bare column name (<c>EntityUid</c>) means the column is not sent and each installation
    /// computes it from that column (<c>AuditLog.EntityID</c>). <c>Key:{Table}</c>, a whole value that is a row ID when the
    /// row's key is <c>Key</c> (<c>AppSettings.DefaultReleaseID</c>), comes with the keyed settings rows after the checkpoint.
    /// </summary>
    internal sealed record EmbeddedPattern(string Lead, string? Table, string? FromColumn, bool InValue)
    {
        public static EmbeddedPattern? Parse(string? rule)
        {
            if (string.IsNullOrEmpty(rule)) return null;
            var open = rule.IndexOf('{');
            if (open < 0) return new EmbeddedPattern("", null, rule, false);
            var close = rule.IndexOf('}', open);
            var lead = rule[..open].TrimEnd(':');
            var tail = rule[(close + 1)..];
            return new EmbeddedPattern(lead, rule[(open + 1)..close], null, tail.StartsWith(':'));
        }
    }

    // ------------------------------------------------------------------ local → wire

    /// <summary>The record's payload (<see cref="SyncPayload.Compose"/>), or null when no row has the Uid.</summary>
    public JsonObject? Read(TableDef table, string uid)
    {
        var key = KeyColumn(table);
        var row = ReadRows(table, $"{SyncSchema.UidColumn} = $uid", ("$uid", uid), includeKey: key).FirstOrDefault();
        if (row is null) return null;
        var localId = row[key];
        row.Remove(key);
        JsonObject? children = null;
        if (SyncSchema.ChildrenOf(table.Name) is { Count: > 0 } childTables)
        {
            children = new JsonObject();
            foreach (var child in childTables)
            {
                if (!Exists(child.Name) || child.ParentColumn is not { } fk) continue;
                var rows = ReadRows(child, $"{fk} = $id", ("$id", ToDb(localId)), includeKey: null, skip: fk);
                children[child.Name] = new JsonArray(rows.Cast<JsonNode?>().ToArray());
            }
        }

        return SyncPayload.Compose(table, row, children);
    }

    /// <summary>The local row ID (or key) of the record with <paramref name="uid"/>, or null.</summary>
    public object? LocalId(TableDef table, string uid) =>
        Db.Query(transaction, $"SELECT {KeyColumn(table)} FROM {table.Name} WHERE {SyncSchema.UidColumn} = $uid",
            r => r.IsDBNull(0) ? null : r.GetValue(0), ("$uid", uid)).FirstOrDefault();

    private List<JsonObject> ReadRows(TableDef table, string where, (string, object?) parameter, string? includeKey, string? skip = null)
    {
        var have = Columns(table.Name);
        var sent = table.Columns.Where(c => IsSent(c) && have.Contains(c.Name)
                                            && !string.Equals(c.Name, skip, StringComparison.OrdinalIgnoreCase)).ToList();
        var select = sent.Select(c => c.Name).ToList();
        if (includeKey is not null) select.Add(includeKey);
        if (select.Count == 0) return [];
        var order = table.SortKey is { } sort && have.Contains(sort) ? $" ORDER BY {sort}" : "";
        var raw = Db.Query(transaction, $"SELECT {string.Join(", ", select)} FROM {table.Name} WHERE {where}{order}", r =>
        {
            var values = new object?[select.Count];
            for (var i = 0; i < select.Count; i++) values[i] = r.IsDBNull(i) ? null : r.GetValue(i);
            return values;
        }, parameter);

        var result = new List<JsonObject>(raw.Count);
        foreach (var values in raw)
        {
            var row = new JsonObject();
            for (var i = 0; i < sent.Count; i++)
            {
                var column = sent[i];
                row[column.Name] = column.Kind switch
                {
                    ColumnKind.Link => LinkToWire(column, values[i]),
                    ColumnKind.EmbeddedLink => JsonValue.Create(EmbeddedToWire(column, values[i] as string)),
                    _ when column.Transform is { } transform => JsonValue.Create(SyncTransform.ToWire(transform, values[i])),
                    _ => ToJson(values[i])
                };
            }

            if (includeKey is not null) row[includeKey] = ToJson(values[^1]);
            result.Add(row);
        }

        return result;
    }

    private JsonNode? LinkToWire(ColumnDef column, object? local)
    {
        if (local is null || SyncSchema.Find(column.Target!) is not { } target) return null;
        if (local is string text && text.Length == 0) return null;
        var uid = Db.Query(transaction, $"SELECT {SyncSchema.UidColumn} FROM {target.Name} WHERE {KeyColumn(target)} = $id",
            r => r.IsDBNull(0) ? null : r.GetString(0), ("$id", local)).FirstOrDefault();
        return uid is null ? null : new JsonObject { ["uid"] = uid };
    }

    /// <summary>
    /// <c>lead:&lt;row ID&gt;:rest</c> → <c>lead:&lt;uid&gt;:rest</c>; any other value (a protocol test code) as it is. A row ID
    /// with no record behind it is sent without one (<c>lead::rest</c>): a local row ID never leaves the installation (§7;
    /// security review of 3 Dec), and the column is NOT NULL.
    /// </summary>
    private string? EmbeddedToWire(ColumnDef column, string? value)
    {
        if (Embedded(column, value) is not { } e) return value;
        var uid = Db.Query(transaction, $"SELECT {SyncSchema.UidColumn} FROM {e.Target.Name} WHERE {KeyColumn(e.Target)} = $id",
            r => r.IsDBNull(0) ? null : r.GetString(0), ("$id", e.Id)).FirstOrDefault();
        return e.Prefix + (uid ?? "") + e.Tail;
    }

    /// <summary>
    /// The reverse. Only a Uid (or no ID, <c>lead::rest</c>) is accepted inside the value: a bare row ID would name an unrelated
    /// local row, so it makes the change invalid. A Uid this installation does not have yet is kept in its Uid form, which
    /// matches no row ID, with an unresolved link that puts the row ID in when the record arrives.
    /// </summary>
    private string? EmbeddedFromWire(ColumnDef column, string? value, string prefixForUnresolved)
    {
        if (Embedded(column, value) is not { } e || e.Id.Length == 0) return value;
        if (!SyncUid.IsValid(e.Id)) throw new InvalidOperationException($"{column.Name} holds '{e.Prefix}…' without a Uid.");
        if (Exists(e.Target.Name) && LocalId(e.Target, e.Id) is { } local)
            return e.Prefix + Convert.ToString(local, CultureInfo.InvariantCulture) + e.Tail;
        Unresolved.Add((prefixForUnresolved + column.Name, e.Target.Name, e.Id));
        return value;
    }

    /// <summary>The embedded-link prefix of a column (<c>verification:</c>), for putting a row ID in once its record arrives.</summary>
    public static string? EmbeddedPrefix(ColumnDef column) =>
        EmbeddedPattern.Parse(column.Rule) is { InValue: true } p ? p.Lead + ":" : null;

    private static (string Prefix, string Id, string Tail, TableDef Target)? Embedded(ColumnDef column, string? value)
    {
        if (value is null || EmbeddedPattern.Parse(column.Rule) is not { InValue: true, Table: { } targetName } pattern) return null;
        var prefix = pattern.Lead + ":";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) || SyncSchema.Find(targetName) is not { } target) return null;
        var rest = value[prefix.Length..];
        var end = rest.IndexOf(':');
        return (prefix, end < 0 ? rest : rest[..end], end < 0 ? "" : rest[end..], target);
    }

    // ------------------------------------------------------------------ wire → local

    /// <summary>
    /// Inserts or updates the record with <paramref name="uid"/> from a pulled payload, and replaces its children when the
    /// payload has them. The caller holds <c>SyncApplying</c>, so nothing is queued. Columns the payload does not carry keep
    /// their local value (a new row gets its placeholder, §4.2).
    /// </summary>
    public WriteOutcome Write(TableDef table, string uid, JsonObject row, JsonObject? children, out object? localId)
    {
        localId = LocalId(table, uid);
        var values = new List<(string Column, object? Value)>();
        if (!Translate(table, uid, row, values, prefix: "")) return WriteOutcome.MissingParent;

        if (localId is null)
        {
            values.Add((SyncSchema.UidColumn, uid));
            foreach (var (column, value) in NewRowDefaults(table, values)) values.Add((column, value));
            var columns = string.Join(", ", values.Select(v => v.Column));
            var parameters = values.Select((v, i) => ($"$p{i}", v.Value)).ToArray();
            Db.Execute(transaction, $"INSERT INTO {table.Name} ({columns}) VALUES ({string.Join(", ", parameters.Select(p => p.Item1))})",
                parameters);
            localId = LocalId(table, uid);
        }
        else if (values.Count > 0)
        {
            var parameters = values.Select((v, i) => ($"$p{i}", v.Value)).Append(("$uid", (object?)uid)).ToArray();
            var set = string.Join(", ", values.Select((v, i) => $"{v.Column} = $p{i}"));
            Db.Execute(transaction, $"UPDATE {table.Name} SET {set} WHERE {SyncSchema.UidColumn} = $uid", parameters);
        }

        if (children is not null && localId is not null) ReplaceChildren(table, uid, localId, children);
        return WriteOutcome.Written;
    }

    private void ReplaceChildren(TableDef table, string uid, object localId, JsonObject children)
    {
        foreach (var child in SyncSchema.ChildrenOf(table.Name))
        {
            if (!Exists(child.Name) || child.ParentColumn is not { } fk) continue;
            if (children[child.Name] is not JsonArray rows) continue;
            Db.Execute(transaction, $"DELETE FROM {child.Name} WHERE {fk} = $id", ("$id", ToDb(localId)));
            var index = 0;
            foreach (var node in rows)
            {
                if (node is not JsonObject childRow) continue;
                var values = new List<(string Column, object? Value)> { (fk, ToDb(localId)) };
                // A child's own required links (TestResults to a test, …) were checked when the root's links were: a child
                // whose link is missing keeps NULL and an unresolved-link row, so the aggregate is never half applied.
                Translate(child, uid, childRow, values, prefix: $"{child.Name}[{index}].", childOptional: true);
                var parameters = values.Select((v, i) => ($"$p{i}", v.Value)).ToArray();
                Db.Execute(transaction, $"INSERT INTO {child.Name} ({string.Join(", ", values.Select(v => v.Column))}) " +
                                        $"VALUES ({string.Join(", ", parameters.Select(p => p.Item1))})", parameters);
                index++;
            }
        }
    }

    /// <summary>Wire values to local ones; false when a required link is missing (the change waits in the inbox).</summary>
    private bool Translate(TableDef table, string uid, JsonObject row, List<(string, object?)> values, string prefix, bool childOptional = false)
    {
        var have = Columns(table.Name);
        foreach (var column in table.Columns)
        {
            if (!IsSent(column) || !have.Contains(column.Name) || !row.TryGetPropertyValue(column.Name, out var node)) continue;
            if (string.Equals(column.Name, table.ParentColumn, StringComparison.OrdinalIgnoreCase)) continue;
            if (column.Kind == ColumnKind.EmbeddedLink)
            {
                values.Add((column.Name, EmbeddedFromWire(column, FromJson(node) as string, prefix)));
                continue;
            }

            if (column.Transform is { } transform)
            {
                // The installation's own value stays while it agrees with the reduced one (a dose report's exact exam date).
                var current = prefix.Length == 0 && Exists(table.Name)
                    ? Db.Query(transaction, $"SELECT {column.Name} FROM {table.Name} WHERE {SyncSchema.UidColumn} = $uid",
                        r => r.IsDBNull(0) ? null : r.GetValue(0), ("$uid", uid)).FirstOrDefault()
                    : null;
                values.Add((column.Name, SyncTransform.FromWire(transform, FromJson(node) as string, current)));
                continue;
            }

            if (column.Kind != ColumnKind.Link)
            {
                values.Add((column.Name, FromJson(node)));
                continue;
            }

            if (node is not JsonObject link || link["uid"]?.GetValue<string>() is not { } targetUid)
            {
                values.Add((column.Name, null));
                continue;
            }

            var target = SyncSchema.Find(column.Target!)!;
            var targetId = Exists(target.Name) ? LocalId(target, targetUid) : null;
            if (targetId is not null)
            {
                values.Add((column.Name, targetId));
                continue;
            }

            if (!column.Optional && !childOptional)
            {
                MissingUid = targetUid;
                return false;
            }

            values.Add((column.Name, null));
            Unresolved.Add((prefix + column.Name, target.Name, targetUid));
        }

        // A column computed from another (AuditLog.EntityID from EntityUid): the local row ID of the record it is about.
        foreach (var column in table.Columns.Where(c => c.Kind == ColumnKind.EmbeddedLink && have.Contains(c.Name)))
        {
            if (EmbeddedPattern.Parse(column.Rule) is not { FromColumn: { } from }) continue;
            var uid2 = row[from]?.GetValue<string>();
            var entityTable = SyncSchema.AuditEntityTable(row["Entity"]?.GetValue<string>());
            var local = uid2 is not null && entityTable is not null && SyncSchema.Find(entityTable) is { } t2 && Exists(t2.Name) ? LocalId(t2, uid2) : null;
            values.Add((column.Name, local is null ? "" : Convert.ToString(local, CultureInfo.InvariantCulture)));
        }

        return true;
    }

    /// <summary>Values for NOT NULL columns a pulled payload never carries: a local-only placeholder (§4.2), the unusable hash (D137).</summary>
    private IEnumerable<(string Column, object? Value)> NewRowDefaults(TableDef table, List<(string Column, object? Value)> given)
    {
        var have = Columns(table.Name);
        foreach (var column in table.Columns)
        {
            if (!have.Contains(column.Name) || given.Any(g => string.Equals(g.Column, column.Name, StringComparison.OrdinalIgnoreCase))) continue;
            if (table.Name == "Users" && column.Name == "Password") yield return (column.Name, PasswordHasher.Unusable);
            else if (table.Name == "Users" && column.Name == "PasswordResetFlag") yield return (column.Name, 0L);
            else if (column.Kind == ColumnKind.LocalOnly && column.Placeholder is { } placeholder) yield return (column.Name, placeholder);
        }
    }

    // ------------------------------------------------------------------ helpers

    public static string KeyColumn(TableDef table) => table.LocalKeyColumn ?? "rowid";

    public bool Exists(string table) => Columns(table).Count > 0;

    private HashSet<string> Columns(string table)
    {
        if (_columns.TryGetValue(table, out var known)) return known;
        var names = Db.Query(transaction, $"PRAGMA table_info({table})", r => r.GetString(1)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _columns[table] = names;
        return names;
    }

    /// <summary>A database value as JSON: integers and reals as numbers, text as a string, a BLOB as <c>{"blob": base64}</c>.</summary>
    public static JsonNode? ToJson(object? value) => value switch
    {
        null or DBNull => null,
        long l => JsonValue.Create(l),
        int i => JsonValue.Create((long)i),
        double d => JsonValue.Create(d),
        string s => JsonValue.Create(s),
        byte[] b => new JsonObject { ["blob"] = Convert.ToBase64String(b) },
        bool b => JsonValue.Create(b ? 1L : 0L),
        _ => JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture))
    };

    /// <summary>The reverse of <see cref="ToJson"/>.</summary>
    public static object? FromJson(JsonNode? node)
    {
        switch (node)
        {
            case null: return null;
            case JsonObject o when o["blob"] is JsonValue b: return Convert.FromBase64String(b.GetValue<string>());
            case JsonValue v:
                if (v.TryGetValue<long>(out var l)) return l;
                if (v.TryGetValue<double>(out var d)) return d;
                if (v.TryGetValue<string>(out var s)) return s;
                if (v.TryGetValue<bool>(out var flag)) return flag ? 1L : 0L;
                if (v.TryGetValue<System.Text.Json.JsonElement>(out var e))
                    return e.ValueKind switch
                    {
                        System.Text.Json.JsonValueKind.Number when e.TryGetInt64(out var n) => n,
                        System.Text.Json.JsonValueKind.Number => e.GetDouble(),
                        System.Text.Json.JsonValueKind.String => e.GetString(),
                        System.Text.Json.JsonValueKind.True => 1L,
                        System.Text.Json.JsonValueKind.False => 0L,
                        _ => null
                    };
                return v.ToString();
            default: return node.ToJsonString();
        }
    }

    private static object? ToDb(JsonNode? node) => FromJson(node);

    private static object? ToDb(object? value) => value;
}
