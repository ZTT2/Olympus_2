using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
/// its own date while the year agrees (D-1 option A). File paths and the paths inside JSON columns go through
/// <see cref="SyncPaths"/>: a tail under the folder each installation builds from its own values, with the file's hash (D165).
/// Keyed settings rows (<c>AppSettings</c>) are found by key from their deterministic Uid, and a value that is a row ID under
/// its key (<c>DefaultReleaseID</c>) travels as a Uid.
/// </para>
/// </summary>
internal sealed class SyncTranslator(SqliteTransaction transaction, string assetsRoot)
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
        ColumnKind.EmbeddedLink => EmbeddedPattern.Parse(column.Rule) is { InValue: true } or { Table: not null },
        ColumnKind.Path or ColumnKind.JsonPaths => true,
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
        var root = new RootContext(table, uid);
        var row = ReadRows(table, $"{SyncSchema.UidColumn} = $uid", ("$uid", uid), includeKey: key, root: root).FirstOrDefault();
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
                var rows = ReadRows(child, $"{fk} = $id", ("$id", ToDb(localId)), includeKey: null, root: root, skip: fk);
                children[child.Name] = new JsonArray(rows.Cast<JsonNode?>().ToArray());
            }
        }

        return SyncPayload.Compose(table, row, children);
    }

    /// <summary>The local row ID (or key) of the record with <paramref name="uid"/>, or null.</summary>
    public object? LocalId(TableDef table, string uid) =>
        Db.Query(transaction, $"SELECT {KeyColumn(table)} FROM {table.Name} WHERE {SyncSchema.UidColumn} = $uid",
            r => r.IsDBNull(0) ? null : r.GetValue(0), ("$uid", uid)).FirstOrDefault();

    /// <summary>The record a row belongs to: its root's raw values, for path folders and keyed values.</summary>
    private sealed class RootContext(TableDef table, string uid)
    {
        public TableDef Table { get; } = table;
        public string Uid { get; } = uid;
        public Dictionary<string, object?>? Raw { get; set; }
    }

    private List<JsonObject> ReadRows(TableDef table, string where, (string, object?) parameter, string? includeKey, RootContext root,
        string? skip = null)
    {
        var have = Columns(table.Name);
        // A child row's own Uid travels inside the record (catalogue 14): series files and test links are named by it, and the
        // receiver's NOT NULL column needs it. A root's Uid is the change's.
        var sent = table.Columns.Where(c => (IsSent(c) || (table.IsChild && c.Kind == ColumnKind.Uid)) && have.Contains(c.Name)
                                            && !string.Equals(c.Name, skip, StringComparison.OrdinalIgnoreCase)).ToList();
        if (sent.Count == 0 && includeKey is null) return [];
        var order = table.SortKey is { } sort && have.Contains(sort) ? $" ORDER BY {sort}" : "";
        var keySelect = includeKey is null ? "" : $", {includeKey} AS __key";
        var raw = Db.Query(transaction, $"SELECT *{keySelect} FROM {table.Name} WHERE {where}{order}", r =>
        {
            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++) values[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            return values;
        }, parameter);

        var result = new List<JsonObject>(raw.Count);
        foreach (var values in raw)
        {
            var local = AsNamed(table, root.Uid, values);
            if (!table.IsChild) root.Raw = values;
            var row = new JsonObject();
            foreach (var column in sent)
            {
                var value = values.GetValueOrDefault(column.Name);
                row[column.Name] = column.Kind switch
                {
                    ColumnKind.Link => LinkToWire(column, value),
                    ColumnKind.EmbeddedLink when EmbeddedPattern.Parse(column.Rule) is { InValue: false, Table: not null } keyed =>
                        KeyedToWire(keyed, values, value),
                    ColumnKind.EmbeddedLink => JsonValue.Create(EmbeddedToWire(column, value as string)),
                    ColumnKind.Path => SyncPaths.ToWire(value as string, FolderOf(column, values, local, root, value as string), assetsRoot,
                        stored => HashOf(table, root, column, stored)),
                    ColumnKind.JsonPaths => JsonPathsToWire(table, column, value as string, values, local, root),
                    _ when column.Transform is { } transform => JsonValue.Create(SyncTransform.ToWire(transform, value)),
                    _ => ToJson(value)
                };
            }

            if (includeKey is not null) row[includeKey] = ToJson(values["__key"]);
            result.Add(row);
        }

        return result;
    }

    // ------------------------------------------------------------------ paths (§7, D165)

    /// <summary>The folder a path column's rule gives for this row: its own values, then its root's; <c>{ID}</c> and <c>{Uid}</c> are the root's.</summary>
    private string? FolderFor(ColumnDef column, IReadOnlyDictionary<string, object?> values, RootContext root) =>
        column.Rule is not { } rule
            ? null
            : SyncPaths.Folder(rule, name => name switch
            {
                "Uid" => root.Uid,
                "ID" => root.Raw?.GetValueOrDefault(KeyColumn(root.Table)) ?? root.Raw?.GetValueOrDefault("ID"),
                _ => values.TryGetValue(name, out var own) && own is not null ? own : root.Raw?.GetValueOrDefault(name)
            });

    /// <summary>The folder of a stored path: the one the named site or unit gives, or the kept record's for a file added there after a merge.</summary>
    private string? FolderOf(ColumnDef column, IReadOnlyDictionary<string, object?> values, IReadOnlyDictionary<string, object?>? local, RootContext root, string? stored)
    {
        var folder = FolderFor(column, values, root);
        if (local is null || string.IsNullOrEmpty(stored) || SyncPaths.AssetRelative(stored, assetsRoot) is not { } relative
            || folder is null || relative == folder || relative.StartsWith(folder + "/", StringComparison.Ordinal)) return folder;
        return FolderFor(column, local, new RootContext(root.Table, root.Uid) { Raw = MergedRaw(root.Raw, local) });
    }

    private static Dictionary<string, object?>? MergedRaw(Dictionary<string, object?>? raw, IReadOnlyDictionary<string, object?> local)
    {
        if (raw is null) return null;
        var copy = new Dictionary<string, object?>(raw, StringComparer.OrdinalIgnoreCase);
        foreach (var (column, value) in local) copy[column] = value;
        return copy;
    }

    /// <summary>The hash and size the file registry holds for a stored path, or null while it is not hashed (or missing).</summary>
    private (string Sha256, long Size)? HashOf(TableDef owner, RootContext root, ColumnDef column, string stored) =>
        Db.Query(transaction, """
                              SELECT Sha256, SizeBytes FROM SyncAttachments
                              WHERE OwnerTable = $t AND OwnerUid = $u AND ColumnName = $c AND LocalPath = $p AND Sha256 IS NOT NULL
                              """, r => ((string, long)?)(r.GetString(0), r.IsDBNull(1) ? 0 : r.GetInt64(1)),
            ("$t", owner.Name), ("$u", root.Uid), ("$c", column.Name), ("$p", stored)).FirstOrDefault();

    /// <summary>A JSON column on the wire: <c>{"json": text with each path as its tail, "files": {tail: {sha256, size}}}</c>.</summary>
    private JsonNode? JsonPathsToWire(TableDef table, ColumnDef column, string? json, IReadOnlyDictionary<string, object?> values,
        IReadOnlyDictionary<string, object?>? local, RootContext root)
    {
        if (json is null) return null;
        var files = new JsonObject();
        var mapped = json;
        foreach (var path in column.JsonPaths ?? [])
            mapped = SyncJsonPath.Map(mapped, path, stored =>
            {
                if (SyncPaths.ToWire(stored, FolderOf(column, values, local, root, stored), assetsRoot, p => HashOf(table, root, column, p)) is not { } wire
                    || wire["path"]?.GetValue<string>() is not { Length: > 0 } tail) return stored;
                if (wire["sha256"] is { } sha) files[tail] = new JsonObject { ["sha256"] = sha.DeepClone(), ["size"] = wire["size"]?.DeepClone() };
                return tail;
            });
        return new JsonObject { ["json"] = mapped, ["files"] = files };
    }

    /// <summary>
    /// Writes a root's path and JSON-path columns once the row exists (a rule may use its local <c>{ID}</c>), registering
    /// each pulled file in <c>SyncAttachments</c> as <c>Missing</c> with its hash for Stage 4 to fetch.
    /// </summary>
    private void WritePaths(TableDef table, string uid, JsonObject row)
    {
        var have = Columns(table.Name);
        var pathColumns = table.Columns.Where(c => c.Kind is ColumnKind.Path or ColumnKind.JsonPaths && have.Contains(c.Name)
                                                   && row.ContainsKey(c.Name)).ToList();
        if (pathColumns.Count == 0) return;
        var root = new RootContext(table, uid) { Raw = RawRow(table, uid) };
        if (root.Raw is null) return;
        var set = new List<(string Column, object? Value)>();
        foreach (var column in pathColumns)
            set.Add((column.Name, LocalPath(table, column, row[column.Name], root.Raw, root)));
        var parameters = set.Select((v, i) => ($"$p{i}", v.Value)).Append(("$uid", (object?)uid)).ToArray();
        Db.Execute(transaction, $"UPDATE {table.Name} SET {string.Join(", ", set.Select((v, i) => $"{v.Column} = $p{i}"))} WHERE {SyncSchema.UidColumn} = $uid",
            parameters);
    }

    private Dictionary<string, object?>? RawRow(TableDef table, string uid) =>
        Db.Query(transaction, $"SELECT *, {KeyColumn(table)} AS __key FROM {table.Name} WHERE {SyncSchema.UidColumn} = $uid", r =>
        {
            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++) values[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            return values;
        }, ("$uid", uid)).FirstOrDefault();

    /// <summary>The local value of a pulled path or JSON-path column (registering its files).</summary>
    private object? LocalPath(TableDef owner, ColumnDef column, JsonNode? node, IReadOnlyDictionary<string, object?> values, RootContext root)
    {
        var folder = FolderFor(column, values, root);
        if (column.Kind == ColumnKind.Path)
        {
            if (SyncPaths.FromWire(node) is not { } file) return null;
            var local = Place(file, folder);
            Register(owner, root.Uid, column, local, file);
            return local;
        }

        if (node is null) return null;
        if (node is not JsonObject o || o["json"] is not JsonValue j || !j.TryGetValue<string>(out var json))
            throw new FormatException("A pulled JSON column with paths has the wrong shape.");
        var files = o["files"] as JsonObject;
        foreach (var path in column.JsonPaths ?? [])
            json = SyncJsonPath.Map(json, path, tail =>
            {
                // A path kept as text (outside the Assets folder on the sender) is left alone; anything relative must stay in its folder.
                if (Path.IsPathFullyQualified(tail) || tail.StartsWith('/') || (tail.Length > 1 && tail[1] == ':')) return tail;
                var wire = new JsonObject { ["path"] = tail };
                if (files?[tail] is JsonObject f)
                {
                    wire["sha256"] = f["sha256"]?.DeepClone();
                    wire["size"] = f["size"]?.DeepClone();
                }

                var file = SyncPaths.FromWire(wire)!;
                var local = Place(file, folder);
                Register(owner, root.Uid, column, local, file);
                return local!;
            }) ?? json;
        return json;
    }

    /// <summary>The local path for a pulled file: under the folder, with a unique name if another file already has it (§7).</summary>
    private string? Place(SyncPaths.WireFile file, string? folder)
    {
        var local = SyncPaths.Local(file, folder);
        if (local is null || file.Text is not null || file.Tail!.Length == 0 || file.Sha256 is not { } sha) return local;
        return SyncPaths.Unique(local, candidate =>
        {
            var registered = Db.Query(transaction, "SELECT Sha256 FROM SyncAttachments WHERE LocalPath = $p AND Sha256 IS NOT NULL",
                r => r.GetString(0), ("$p", candidate));
            if (registered.Count > 0) return registered.Any(h => !string.Equals(h, sha, StringComparison.OrdinalIgnoreCase));
            return File.Exists(Path.Combine(assetsRoot, candidate.Replace('/', Path.DirectorySeparatorChar)));
        });
    }

    private void Register(TableDef owner, string rootUid, ColumnDef column, string? local, SyncPaths.WireFile file)
    {
        if (local is null || file.Text is not null || file.Tail is not { Length: > 0 }) return;
        var present = File.Exists(Path.Combine(assetsRoot, local.Replace('/', Path.DirectorySeparatorChar)));
        // A file already on disk under that name is there; an image series' files wait until the series is opened (D-5,
        // D201); every other file is fetched after the pull (SyncFiles). The service has each pulled file: its sender
        // uploaded it before pushing the record (D200).
        var state = present ? SyncFiles.Present : SyncFiles.IsSeriesFile(owner.Name, column.Name) ? SyncFiles.NotDownloaded : SyncFiles.Missing;
        Db.Execute(transaction, """
                                INSERT INTO SyncAttachments (Uid, OwnerTable, OwnerUid, ColumnName, LocalPath, Sha256, SizeBytes, State, UploadedSha256)
                                VALUES (lower(hex(randomblob(16))), $t, $o, $c, $p, $h, $s, $st, $h)
                                ON CONFLICT (OwnerTable, OwnerUid, ColumnName, LocalPath) DO UPDATE SET Sha256 = excluded.Sha256,
                                    SizeBytes = excluded.SizeBytes, UploadedSha256 = excluded.Sha256,
                                    State = CASE WHEN SyncAttachments.Sha256 = excluded.Sha256 THEN SyncAttachments.State ELSE excluded.State END
                                """,
            ("$t", owner.Name), ("$o", rootUid), ("$c", column.Name), ("$p", local), ("$h", file.Sha256), ("$s", file.Size),
            ("$st", state));
    }

    // ------------------------------------------------------------------ keyed settings rows

    /// <summary>The key of a keyed settings row from its deterministic Uid (<c>AppSettings</c>: <c>SettingUid(key)</c>), or null.</summary>
    private static string? KeyOf(TableDef table, string uid) =>
        table.SyncedKeys?.FirstOrDefault(k => SyncUid.Deterministic(table.Name, k) == uid);

    private JsonNode? KeyedToWire(EmbeddedPattern pattern, IReadOnlyDictionary<string, object?> values, object? value)
    {
        var keyColumn = values.Keys.FirstOrDefault(k => k.Equals("Key", StringComparison.OrdinalIgnoreCase));
        var key = keyColumn is null ? null : values[keyColumn] as string;
        if (!string.Equals(key, pattern.Lead, StringComparison.Ordinal) || SyncSchema.Find(pattern.Table!) is not { } target) return ToJson(value);
        var id = Convert.ToString(value, CultureInfo.InvariantCulture);
        if (string.IsNullOrEmpty(id)) return null;
        var uid = Db.Query(transaction, $"SELECT {SyncSchema.UidColumn} FROM {target.Name} WHERE {KeyColumn(target)} = $id",
            r => r.IsDBNull(0) ? null : r.GetString(0), ("$id", id)).FirstOrDefault();
        return uid is null ? null : new JsonObject { ["uid"] = uid };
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

        if (_merges ??= MergedLinks.Any(transaction))
            MergedLinks.Forget(transaction, table.Name, uid, row.Select(p => p.Key).Where(c => table.Column(c) is { Kind: ColumnKind.Link or ColumnKind.Synced }).ToList());

        if (localId is null)
        {
            values.Add((SyncSchema.UidColumn, uid));
            // Paths are written once the row exists (a folder rule may use its row ID); a NOT NULL path column holds "" until then.
            foreach (var column in table.Columns.Where(c => c.Kind is ColumnKind.Path or ColumnKind.JsonPaths && row.ContainsKey(c.Name)
                                                            && Columns(table.Name).Contains(c.Name)))
                values.Add((column.Name, ""));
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

        if (localId is not null) WritePaths(table, uid, row);
        if (children is not null && localId is not null) ReplaceChildren(table, uid, localId, children);
        return WriteOutcome.Written;
    }

    private void ReplaceChildren(TableDef table, string uid, object localId, JsonObject children)
    {
        var root = new RootContext(table, uid) { Raw = RawRow(table, uid) };
        foreach (var child in SyncSchema.ChildrenOf(table.Name))
        {
            if (!Exists(child.Name) || child.ParentColumn is not { } fk) continue;
            if (children[child.Name] is not JsonArray rows) continue;
            if (_merges ??= MergedLinks.Any(transaction))
                MergedLinks.Forget(transaction, child.Name, uid, child.Columns.Where(c => c.Kind == ColumnKind.Link).Select(c => c.Name).ToList());
            Db.Execute(transaction, $"DELETE FROM {child.Name} WHERE {fk} = $id", ("$id", ToDb(localId)));
            Db.Execute(transaction, "DELETE FROM SyncAttachments WHERE OwnerTable = $t AND OwnerUid = $u", ("$t", child.Name), ("$u", uid));
            var index = 0;
            foreach (var node in rows)
            {
                if (node is not JsonObject childRow) continue;
                var values = new List<(string Column, object? Value)> { (fk, ToDb(localId)) };
                // A child's own required links (TestResults to a test, …) were checked when the root's links were: a child
                // whose link is missing keeps NULL and an unresolved-link row, so the aggregate is never half applied.
                Translate(child, uid, childRow, values, prefix: $"{child.Name}[{index}].", childOptional: true);
                // A child row's own Uid (catalogue 14); one from an older sender has none, so it gets a new one here.
                var have = Columns(child.Name);
                if (have.Contains(SyncSchema.UidColumn) && !values.Any(v => string.Equals(v.Column, SyncSchema.UidColumn, StringComparison.OrdinalIgnoreCase)))
                    values.Add((SyncSchema.UidColumn,
                        childRow[SyncSchema.UidColumn] is JsonValue sentUid && sentUid.TryGetValue<string>(out var childUid) && SyncUid.IsValid(childUid)
                            ? childUid : SyncUid.New()));
                // A child's paths (series files, verification photos) go under the folder its root's values give.
                var own = values.ToDictionary(v => v.Column, v => v.Value, StringComparer.OrdinalIgnoreCase);
                foreach (var column in child.Columns.Where(c => c.Kind is ColumnKind.Path or ColumnKind.JsonPaths && have.Contains(c.Name)
                                                                && childRow.ContainsKey(c.Name)))
                    values.Add((column.Name, LocalPath(child, column, childRow[column.Name], own, root)));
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
            if (column.Kind is ColumnKind.Path or ColumnKind.JsonPaths) continue;   // written once the row exists (WritePaths)
            if (column.Kind == ColumnKind.EmbeddedLink && EmbeddedPattern.Parse(column.Rule) is { InValue: false, Table: { } keyedTable } keyed)
            {
                values.Add((column.Name, KeyedFromWire(table, uid, column, keyed, keyedTable, node, prefix)));
                continue;
            }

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

    /// <summary>A keyed value from the wire: under its key (<c>DefaultReleaseID</c>) a Uid becomes the local row ID; else the value as it is.</summary>
    private object? KeyedFromWire(TableDef table, string uid, ColumnDef column, EmbeddedPattern pattern, string targetName, JsonNode? node, string prefix)
    {
        if (!string.Equals(KeyOf(table, uid), pattern.Lead, StringComparison.Ordinal)) return FromJson(node);
        if (node is null) return null;
        if (node is not JsonObject link || link["uid"]?.GetValue<string>() is not { } targetUid || !SyncUid.IsValid(targetUid))
            throw new FormatException($"{table.Name}.{column.Name} under '{pattern.Lead}' must be a Uid.");
        if (SyncSchema.Find(targetName) is { } target && Exists(target.Name) && LocalId(target, targetUid) is { } local)
            return Convert.ToString(local, CultureInfo.InvariantCulture);
        Unresolved.Add((prefix + column.Name, targetName, targetUid));
        return null;
    }

    /// <summary>
    /// Values for NOT NULL columns a pulled payload never carries: a local-only placeholder (§4.2), the unusable hash (D137), a
    /// client-hidden column's placeholder.
    /// </summary>
    private IEnumerable<(string Column, object? Value)> NewRowDefaults(TableDef table, List<(string Column, object? Value)> given)
    {
        var have = Columns(table.Name);
        foreach (var column in table.Columns)
        {
            if (!have.Contains(column.Name) || given.Any(g => string.Equals(g.Column, column.Name, StringComparison.OrdinalIgnoreCase))) continue;
            if (column.Kind == ColumnKind.LocalKey && table.SyncedKeys is { Count: > 0 } && given.FirstOrDefault(g => g.Column == SyncSchema.UidColumn).Value is string uid)
                yield return (column.Name, KeyOf(table, uid) ?? throw new FormatException($"{table.Name} has no synced key with that Uid."));
            else if (table.Name == "Users" && column.Name == "Password") yield return (column.Name, PasswordHasher.Unusable);
            else if (table.Name == "Users" && column.Name == "PasswordResetFlag") yield return (column.Name, 0L);
            else if (column.Kind == ColumnKind.LocalOnly && column.Placeholder is { } placeholder) yield return (column.Name, placeholder);
            // A client-hidden column never reaches a client installation (the client-dashboard decision): a NOT NULL one gets its placeholder.
            else if (column.ClientHidden && column.Placeholder is { } hiddenPlaceholder)
                yield return (column.Name, hiddenPlaceholder == SyncSchema.SignedInUserPlaceholder ? SignedInUserId() : (object?)hiddenPlaceholder);
        }
    }

    /// <summary>The signed-in account's Users ID (D192's SyncSession), else the first account's: a hidden assignee that the foreign key accepts.</summary>
    private long? SignedInUserId() =>
        (Exists("SyncSession")
            ? Db.Query(transaction, "SELECT u.ID FROM Users u JOIN SyncSession s ON s.Account = u.Username", r => (long?)r.GetInt64(0)).FirstOrDefault()
            : null)
        ?? Db.Query(transaction, "SELECT MIN(ID) FROM Users", r => r.IsDBNull(0) ? null : (long?)r.GetInt64(0)).FirstOrDefault();

    // ------------------------------------------------------------------ helpers

    public static string KeyColumn(TableDef table) => table.LocalKeyColumn ?? "rowid";

    public bool Exists(string table) => Columns(table).Count > 0;

    // ------------------------------------------------------------------ links moved by a merge (Q72)

    private bool? _merges;

    /// <summary>
    /// Puts back the site or unit a row names where its local link was moved to the record that one was merged into
    /// (<see cref="MergedLinks"/>): a merge changes no record, so its payload, its hash and its signature stay. Returns the local
    /// values before that, for a file added since under the kept record's folder; null when nothing was moved.
    /// </summary>
    private Dictionary<string, object?>? AsNamed(TableDef table, string rootUid, Dictionary<string, object?> values)
    {
        if (!(_merges ??= MergedLinks.Any(transaction))) return null;
        Dictionary<string, object?>? local = null;
        foreach (var entry in MergedLinks.Of(transaction, rootUid).Where(g => g.Key.Table == table.Name))
        {
            var column = entry.Key.Column;
            if (!values.TryGetValue(column, out var value) || value is null) continue;
            foreach (var (target, kept, original) in entry)
            {
                if (table.Column(column)?.Kind != ColumnKind.Link)
                {
                    if (!string.Equals(value as string, kept, StringComparison.Ordinal)) continue;
                    local ??= new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase);
                    values[column] = original;
                    break;
                }

                var linked = SyncSchema.Find(target)!;
                if (LocalId(linked, kept) is not { } keptId || LocalId(linked, original) is not { } originalId
                    || Convert.ToString(value, CultureInfo.InvariantCulture) != Convert.ToString(keptId, CultureInfo.InvariantCulture)) continue;
                local ??= new Dictionary<string, object?>(values, StringComparer.OrdinalIgnoreCase);
                values[column] = originalId;
                break;
            }
        }

        return local;
    }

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
