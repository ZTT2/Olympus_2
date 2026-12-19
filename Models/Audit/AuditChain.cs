using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus.Sync.Contracts;
using Olympus_2.Services;

namespace Olympus_2.Models.Audit;

/// <summary>What <see cref="AuditChain.Verify"/> found.</summary>
/// <param name="Checked">Entries in the chain that were checked.</param>
/// <param name="Legacy">Entries written before the chain started (not covered).</param>
/// <param name="FirstBreakId">The ID of the first entry that does not fit the chain, or null when the chain is whole.</param>
/// <param name="Problem">What is wrong with that entry, or null.</param>
/// <param name="HeadHash">The hash of the newest sealed entry.</param>
/// <param name="Unsealed">Entries after the newest sealed one (they arrived by sync and wait to be sealed; not a break).</param>
public sealed record AuditChainResult(long Checked, long Legacy, long? FirstBreakId, string? Problem, string? HeadHash, long Unsealed = 0)
{
    public bool IsWhole => FirstBreakId is null;

    public string Summary => IsWhole
        ? Checked == 0
            ? "The chain has no entries yet."
            : $"The chain is whole: {Checked.ToString("N0", CultureInfo.InvariantCulture)} entries checked" +
              (Legacy > 0 ? $", {Legacy.ToString("N0", CultureInfo.InvariantCulture)} older entries from before the chain are not covered" : string.Empty) +
              (Unsealed > 0 ? $", {Unsealed.ToString("N0", CultureInfo.InvariantCulture)} newer entries wait to be sealed" : string.Empty) +
              $". Latest hash {Short(HeadHash)}."
        : $"The chain breaks at entry {FirstBreakId}: {Problem}";

    internal static string Short(string? hash) => hash is { Length: > 12 } ? hash[..12] : hash ?? "(none)";
}

/// <summary>
/// B5.23: a tamper-evident audit trail. Each entry's <c>Hash</c> is HMAC-SHA256 (key kept outside the database) of the previous
/// entry's hash and the entry's own fields, its <c>EntityUid</c> included, so editing, removing, retargeting or inserting an entry
/// inside the chain breaks every hash after it, and <see cref="Verify"/> names the first one. The chain is per database: it covers
/// the entries in this database in ID order, whether written here or pulled by sync (a pulled entry is sealed the next time one is
/// written or <see cref="SealPending"/> runs). It starts at a genesis entry written when the database is upgraded; older entries
/// are not covered.
/// Where the chain stands is kept in <c>AuditChainMark</c> (local, never synced): the newest sealed ID and its hash. Entries
/// at or below it must have their hash, so blanking hashes or removing the tail is a break; <see cref="Seal"/> only touches entries
/// above it, and <see cref="Verify"/> writes nothing to the database. The key and an anchor (the newest sealed ID and its hash)
/// live in the device secret store (DPAPI, Keychain, libsecret; <see cref="DatabaseEncryption.Device"/>) or, when the app has not
/// prepared one, in a user-only key file in the folder next to the database. Someone who edits the database file and recomputes
/// the chain cannot make the hashes without the key, and a copy of the database rolled back to an earlier state differs from the anchor.
/// </summary>
public static class AuditChain
{
    public const string GenesisEntity = "AuditChain";
    public const string GenesisAction = "Started";

    /// <summary>The unit separator makes the field boundaries unambiguous together with the length prefixes.</summary>
    internal static string Canonical(string at, string user, string entity, string entityId, string action, string? field, string? oldValue, string? newValue, string? entityUid)
    {
        var sb = new StringBuilder();
        foreach (var part in new[] { at, user, entity, entityId, action, field, oldValue, newValue, entityUid })
        {
            if (part is null) sb.Append('-');
            else sb.Append('+').Append(part.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(part);
            sb.Append('\u001f');
        }

        return sb.ToString();
    }

    internal static string HashOf(byte[] key, string previousHash, string canonical) =>
        Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(previousHash + "\n" + canonical))).ToLowerInvariant();

    private sealed record Row(long Id, string Canonical, string? Hash);

    private static Row ReadRow(SqliteDataReader r) => new(r.GetInt64(0),
        Canonical(r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
            r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8),
            r.IsDBNull(10) ? null : r.GetString(10)),
        r.IsDBNull(9) ? null : r.GetString(9));

    private const string RowSql = "SELECT ID, At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue, Hash, EntityUid FROM AuditLog";

    // ------------------------------------------------------------------ the mark (in the database) and the key and anchor (outside it)

    private sealed record Mark(long StartId, long SealedId, string Head);

    private const string MarkTableSql = "CREATE TABLE IF NOT EXISTS AuditChainMark (Id INTEGER PRIMARY KEY CHECK (Id = 1), StartId INTEGER NOT NULL, SealedId INTEGER NOT NULL, Head TEXT NOT NULL)";

    private static Mark? ReadMark(SqliteConnection connection) =>
        Db.TableExists(connection, "AuditChainMark")
            ? Db.Query(connection, "SELECT StartId, SealedId, Head FROM AuditChainMark WHERE Id = 1", r => new Mark(r.GetInt64(0), r.GetInt64(1), r.GetString(2))).FirstOrDefault()
            : null;

    private static Mark? ReadMark(SqliteTransaction transaction) =>
        Db.Query(transaction, "SELECT StartId, SealedId, Head FROM AuditChainMark WHERE Id = 1", r => new Mark(r.GetInt64(0), r.GetInt64(1), r.GetString(2))).FirstOrDefault();

    private static void WriteMark(SqliteTransaction transaction, Mark mark) =>
        Db.Execute(transaction, """
                                INSERT INTO AuditChainMark (Id, StartId, SealedId, Head) VALUES (1, $s, $i, $h)
                                ON CONFLICT (Id) DO UPDATE SET StartId = excluded.StartId, SealedId = excluded.SealedId, Head = excluded.Head
                                """, ("$s", mark.StartId), ("$i", mark.SealedId), ("$h", mark.Head));

    /// <summary>Tests: where the device secrets are kept instead of the app's store (a folder next to the database is the default fallback).</summary>
    internal static Func<string, IDeviceSecrets?>? SecretsOverride { get; set; }

    private static string DatabaseId(SqliteConnection connection)
    {
        var path = string.IsNullOrEmpty(connection.DataSource) ? ":memory:" : Path.GetFullPath(connection.DataSource);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..24];
    }

    private static string KeyName(string id) => $"audit-chain-key-{id}";
    internal static string AnchorName(string id) => $"audit-chain-head-{id}";
    internal static string KeyNameFor(string dataSource) => KeyName(DatabaseIdOf(dataSource));
    internal static string AnchorNameFor(string dataSource) => AnchorName(DatabaseIdOf(dataSource));
    private static string DatabaseIdOf(string dataSource) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(dataSource))))[..24];

    /// <summary>The secret store: the app's device store when it has prepared one, else a user-only file in the folder next to the database.</summary>
    private static IDeviceSecrets Secrets(SqliteConnection connection) => SecretsAt(connection.DataSource);

    internal static IDeviceSecrets SecretsAt(string dataSource)
    {
        if (SecretsOverride?.Invoke(dataSource) is { } over) return over;
        if (DatabaseEncryption.Device is { } device) return device.Secrets;
        var folder = Path.GetDirectoryName(Path.GetFullPath(string.IsNullOrEmpty(dataSource) ? "." : dataSource))!;
        return new UserOnlyFileSecrets(folder);
    }

    private static readonly ConcurrentDictionary<string, byte[]> Keys = new(StringComparer.Ordinal);

    /// <summary>The chain's key, or null when there is none (or it cannot be read) and <paramref name="create"/> is false or the store refuses.</summary>
    private static byte[]? Key(SqliteConnection connection, bool create)
    {
        var id = DatabaseId(connection);
        if (Keys.TryGetValue(id, out var cached)) return cached;
        try
        {
            var secrets = Secrets(connection);
            var key = secrets.Read(KeyName(id));
            if (key is not { Length: >= 32 } && create)
            {
                key = RandomNumberGenerator.GetBytes(32);
                secrets.Write(KeyName(id), key);
            }

            if (key is not { Length: >= 32 }) return null;
            Keys[id] = key;
            return key;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException)
        {
            LogService.Warn("Audit chain: the key could not be read or written", e);
            return null;
        }
    }

    private sealed record Anchor(long Id, string Head);

    private static Anchor? ReadAnchor(SqliteConnection connection)
    {
        try
        {
            if (Secrets(connection).Read(AnchorName(DatabaseId(connection))) is not { Length: > 0 } bytes) return null;
            var text = Encoding.UTF8.GetString(bytes);
            var colon = text.IndexOf(':');
            return colon > 0 && long.TryParse(text[..colon], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? new Anchor(id, text[(colon + 1)..]) : new Anchor(-1, text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException)
        {
            return null;
        }
    }

    private static void WriteAnchor(SqliteConnection connection, long id, string head) => WriteAnchorAt(connection.DataSource, id, head);

    private static void WriteAnchorAt(string dataSource, long id, string head)
    {
        try
        {
            Secrets(dataSource).Write(AnchorName(DatabaseIdOf(dataSource)), Encoding.UTF8.GetBytes(id.ToString(CultureInfo.InvariantCulture) + ":" + head));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException)
        {
            LogService.Warn("Audit chain: the anchor could not be written", e);
        }
    }

    private static IDeviceSecrets Secrets(string dataSource) => SecretsAt(dataSource);

    /// <summary>
    /// The newest seal of one transaction. SQLite's commit hook writes it to the anchor the moment that transaction commits (and the
    /// rollback hook cancels it), so the anchor is never a seal behind and never ahead of the database.
    /// </summary>
    private sealed class AnchorHook(string dataSource, long id, string head)
    {
        public string DataSource { get; } = dataSource;
        public long Id { get; } = id;
        public string Head { get; } = head;
        public bool Cancelled { get; set; }
        public bool Done { get; set; }
    }

    private static readonly SQLitePCL.delegate_commit CommitHook = state =>
    {
        try
        {
            if (state is AnchorHook { Cancelled: false, Done: false } hook)
            {
                hook.Done = true;
                WriteAnchorAt(hook.DataSource, hook.Id, hook.Head);
            }
        }
        catch (Exception e)
        {
            LogService.Warn("Audit chain: the anchor could not be written", e);   // never let an exception reach SQLite
        }

        return 0;
    };

    private static readonly SQLitePCL.delegate_rollback RollbackHook = state =>
    {
        if (state is AnchorHook hook) hook.Cancelled = true;
    };

    private static void WriteAnchorWhenCommitted(SqliteConnection connection, long id, string head)
    {
        if (connection.Handle is not { IsInvalid: false } handle) return;
        var hook = new AnchorHook(connection.DataSource, id, head);
        SQLitePCL.raw.sqlite3_commit_hook(handle, CommitHook, hook);
        SQLitePCL.raw.sqlite3_rollback_hook(handle, RollbackHook, hook);
    }

    // ------------------------------------------------------------------ writing

    /// <summary>
    /// True when this database has never had a chain: the secret store holds no anchor for it, and no key either unless nothing is sealed
    /// (a key left by a first write that rolled back). Never true for a database whose mark was removed.
    /// </summary>
    private static bool MayStartChain(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        if (ReadAnchor(connection) is not null) return false;
        if (Key(connection, create: false) is null) return true;
        var sealedEntries = transaction is null
            ? Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog WHERE Hash IS NOT NULL")
            : Db.ScalarLong(transaction, "SELECT COUNT(*) FROM AuditLog WHERE Hash IS NOT NULL");
        return sealedEntries == 0;
    }

    /// <summary>Writes the genesis entry when the chain has not started and the trail holds older entries; called when the table is created or upgraded.</summary>
    public static void EnsureStarted(SqliteConnection connection)
    {
        Db.Execute(connection, MarkTableSql);
        if (ReadMark(connection) is not null || !MayStartChain(connection)) return;
        var older = Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog");
        if (older == 0) return;   // an empty trail needs no genesis entry: its first entry starts the chain
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM AuditLog WHERE Hash IS NOT NULL") == 0)
            Db.Execute(transaction, """
                                    INSERT INTO AuditLog (At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue)
                                    VALUES ($at, 'Olympus', $entity, '', $action, 'Entries before', NULL, $older)
                                    """, ("$at", DateTime.UtcNow.ToString("O")), ("$entity", GenesisEntity), ("$action", GenesisAction),
                ("$older", older.ToString(CultureInfo.InvariantCulture)));
        Seal(transaction);
        transaction.Commit();
    }

    /// <summary>
    /// Gives a hash to every entry above the mark, in ID order: the entry just written, and any pulled by sync meanwhile; entries at or
    /// below the mark are never touched. Inside the caller's transaction. When the key cannot be had the entries wait unsealed.
    /// </summary>
    internal static void Seal(SqliteTransaction transaction)
    {
        var connection = transaction.Connection!;
        Db.Execute(transaction, MarkTableSql);
        var mark = ReadMark(transaction);
        var fresh = mark is null;
        byte[]? key;
        if (fresh)
        {
            // A chain starts only where this database has never had one: no anchor, and no key together with sealed entries. A mark that
            // is missing while the key or the anchor exists was removed: nothing is sealed or hashed again (Verify says so).
            if (!MayStartChain(connection, transaction)) return;
            // The chain starts at its genesis entry (older entries stay outside it), else at the first entry. A chain from before
            // the mark existed (hashes without one) is taken over: its hashes are made again with the key.
            var legacyFirst = Db.Query(transaction, "SELECT MIN(ID) FROM AuditLog WHERE Hash IS NOT NULL", r => r.IsDBNull(0) ? (long?)null : r.GetInt64(0)).FirstOrDefault();
            var genesis = Db.Query(transaction, "SELECT MIN(ID) FROM AuditLog WHERE Entity = $e AND Action = $a",
                r => r.IsDBNull(0) ? (long?)null : r.GetInt64(0), ("$e", GenesisEntity), ("$a", GenesisAction)).FirstOrDefault();
            var startId = legacyFirst is { } l ? l - 1 : genesis is { } g ? g - 1 : 0;
            key = Key(connection, create: true);
            if (key is null) return;
            mark = new Mark(startId, startId, string.Empty);
        }
        else
        {
            key = Key(connection, create: false);
            if (key is null) return;   // the key is gone: Verify says so; a new key would start a chain nobody can check against the old one
        }

        mark ??= new Mark(0, 0, string.Empty);
        // The Uid is part of what is hashed, so it is filled before the entry is sealed (a pulled entry for a record that arrived since).
        var catalogued = SyncSchema.AuditEntities.Keys.ToList();
        if (catalogued.Count > 0 && Db.ScalarLong(transaction,
                $"SELECT COUNT(*) FROM AuditLog WHERE ID > $id AND EntityUid IS NULL AND Entity IN ({string.Join(", ", catalogued.Select((_, i) => "$e" + i))})",
                catalogued.Select((e, i) => ($"$e{i}", (object?)e)).Append(("$id", (object?)mark.SealedId)).ToArray()) > 0)
            SyncStore.BackfillAuditEntityUid(transaction, hashColumn: true);
        var head = mark.Head;
        var sealedId = mark.SealedId;
        foreach (var row in Db.Query(transaction, $"{RowSql} WHERE ID > $id ORDER BY ID", ReadRow, ("$id", mark.SealedId)))
        {
            head = HashOf(key, head, row.Canonical);
            Db.Execute(transaction, "UPDATE AuditLog SET Hash = $h WHERE ID = $id", ("$h", head), ("$id", row.Id));
            sealedId = row.Id;
        }

        if (sealedId == mark.SealedId && !fresh) return;
        WriteMark(transaction, mark with { SealedId = sealedId, Head = head });
        WriteAnchorWhenCommitted(connection, sealedId, head);
    }

    /// <summary>Seals the entries that arrived by sync since the last write, in a transaction of its own. Call it before <see cref="Verify"/>.</summary>
    public static void SealPending()
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM AuditLog") > 0) Seal(transaction);
        transaction.Commit();
    }

    // ------------------------------------------------------------------ checking

    /// <summary>
    /// Checks the chain against the mark, the key and the anchor. Writes nothing to the database; entries after the mark are
    /// counted as waiting, not as breaks. When the chain is whole the anchor moves up to its head.
    /// </summary>
    public static AuditChainResult Verify()
    {
        using var connection = Db.Open();
        var mark = ReadMark(connection);
        var anchor = ReadAnchor(connection);
        var total = Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog");
        if (mark is null)
        {
            var hashed = Db.Query(connection, "SELECT MIN(ID) FROM AuditLog WHERE Hash IS NOT NULL", r => r.IsDBNull(0) ? (long?)null : r.GetInt64(0)).FirstOrDefault();
            if (hashed is { } first) return new AuditChainResult(0, 0, first, "the chain's mark was removed.", null);
            if (anchor is not null) return new AuditChainResult(0, total, anchor.Id, "the chain's mark was removed; this computer remembers the chain.", anchor.Head);
            return new AuditChainResult(0, total, null, null, null);
        }

        var legacy = Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog WHERE ID <= $id", ("$id", mark.StartId));
        var unsealed = Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog WHERE ID > $id", ("$id", mark.SealedId));
        if (Key(connection, create: false) is not { } key)
            return new AuditChainResult(0, legacy, mark.StartId + 1, "this computer holds no key for the chain (a copied or restored database), so it cannot be checked.", null, unsealed);
        var previous = string.Empty;
        long count = 0, lastId = mark.StartId;
        foreach (var row in Db.Query(connection, $"{RowSql} WHERE ID > $s AND ID <= $e ORDER BY ID", ReadRow, ("$s", mark.StartId), ("$e", mark.SealedId)))
        {
            if (row.Hash is null) return new AuditChainResult(count, legacy, row.Id, "its hash is missing.", previous, unsealed);
            var expected = HashOf(key, previous, row.Canonical);
            if (!string.Equals(expected, row.Hash, StringComparison.Ordinal))
                return new AuditChainResult(count, legacy, row.Id, "it was changed, or an entry before it was changed, removed or inserted.", previous, unsealed);
            previous = expected;
            lastId = row.Id;
            count++;
        }

        if (lastId != mark.SealedId || !string.Equals(previous, mark.Head, StringComparison.Ordinal))
            return new AuditChainResult(count, legacy, mark.SealedId, "the newest sealed entries are missing.", previous, unsealed);
        var strange = Db.Query(connection, "SELECT MIN(ID) FROM AuditLog WHERE ID > $id AND Hash IS NOT NULL", r => r.IsDBNull(0) ? (long?)null : r.GetInt64(0), ("$id", mark.SealedId)).FirstOrDefault();
        if (strange is { } stray) return new AuditChainResult(count, legacy, stray, "it carries a hash but was never sealed here.", previous, unsealed);
        if (anchor is not null)
        {
            if (anchor.Id > mark.SealedId)
                return new AuditChainResult(count, legacy, anchor.Id, "this computer remembers a longer chain: the end of it was cut off, or an older copy of the database was put back.", previous, unsealed);
            var at = Db.Query(connection, "SELECT Hash FROM AuditLog WHERE ID = $id", r => r.IsDBNull(0) ? null : r.GetString(0), ("$id", anchor.Id)).FirstOrDefault();
            if (anchor.Id >= 0 && !string.Equals(at, anchor.Head, StringComparison.Ordinal))
                return new AuditChainResult(count, legacy, anchor.Id, "it does not match what this computer remembers of the chain: the chain was made again.", previous, unsealed);
        }

        if (anchor is null || anchor.Id < mark.SealedId)
        {
            WriteAnchor(connection, mark.SealedId, mark.Head);
        }

        return new AuditChainResult(count, legacy, null, null, previous, unsealed);
    }
}
