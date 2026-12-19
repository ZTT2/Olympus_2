using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Audit;

/// <summary>What <see cref="AuditChain.Verify"/> found.</summary>
/// <param name="Checked">Entries in the chain that were checked.</param>
/// <param name="Legacy">Entries written before the chain started (not covered).</param>
/// <param name="FirstBreakId">The ID of the first entry that does not fit the chain, or null when the chain is whole.</param>
/// <param name="Problem">What is wrong with that entry, or null.</param>
/// <param name="HeadHash">The hash of the newest entry: note it down or anchor it elsewhere to catch a later cut-off tail.</param>
public sealed record AuditChainResult(long Checked, long Legacy, long? FirstBreakId, string? Problem, string? HeadHash)
{
    public bool IsWhole => FirstBreakId is null;

    public string Summary => IsWhole
        ? Checked == 0
            ? "The chain has no entries yet."
            : $"The chain is whole: {Checked.ToString("N0", CultureInfo.InvariantCulture)} entries checked" +
              (Legacy > 0 ? $", {Legacy.ToString("N0", CultureInfo.InvariantCulture)} older entries from before the chain are not covered" : string.Empty) +
              $". Latest hash {Short(HeadHash)}."
        : $"The chain breaks at entry {FirstBreakId}: {Problem}";

    internal static string Short(string? hash) => hash is { Length: > 12 } ? hash[..12] : hash ?? "(none)";
}

/// <summary>
/// B5.23: a tamper-evident audit trail. Each entry's <c>Hash</c> is SHA-256 of the previous entry's hash and the entry's own
/// fields, so editing, removing or inserting an entry inside the chain breaks every hash after it, and
/// <see cref="Verify"/> names the first one. The chain is per database: it covers the entries in this database in ID order,
/// whether written here or pulled by sync (a pulled entry is sealed into the chain the next time one is written or checked).
/// It starts at a genesis entry written when the database is upgraded; older entries are not covered. The chain cannot
/// see a cut-off tail on its own: keep the latest hash (shown by Verify) somewhere else to catch that.
/// </summary>
public static class AuditChain
{
    public const string GenesisEntity = "AuditChain";
    public const string GenesisAction = "Started";

    /// <summary>The unit separator makes the field boundaries unambiguous together with the length prefixes.</summary>
    internal static string Canonical(string at, string user, string entity, string entityId, string action, string? field, string? oldValue, string? newValue)
    {
        var sb = new StringBuilder();
        foreach (var part in new[] { at, user, entity, entityId, action, field, oldValue, newValue })
        {
            if (part is null) sb.Append('-');
            else sb.Append('+').Append(part.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(part);
            sb.Append('\u001f');
        }

        return sb.ToString();
    }

    internal static string HashOf(string previousHash, string canonical) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(previousHash + "\n" + canonical))).ToLowerInvariant();

    private sealed record Row(long Id, string Canonical, string? Hash);

    private static Row ReadRow(SqliteDataReader r) => new(r.GetInt64(0),
        Canonical(r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
            r.IsDBNull(6) ? null : r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7), r.IsDBNull(8) ? null : r.GetString(8)),
        r.IsDBNull(9) ? null : r.GetString(9));

    private const string RowSql = "SELECT ID, At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue, Hash FROM AuditLog";

    /// <summary>Writes the genesis entry when no entry has a hash yet; called when the table is created or upgraded.</summary>
    public static void EnsureStarted(SqliteConnection connection)
    {
        if (Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog WHERE Hash IS NOT NULL") > 0) return;
        var older = Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog");
        if (older == 0) return;   // an empty trail needs no genesis entry: its first entry starts the chain
        using var transaction = connection.BeginTransaction();
        Db.Execute(transaction, """
                                INSERT INTO AuditLog (At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue)
                                VALUES ($at, 'Olympus', $entity, '', $action, 'Entries before', NULL, $older)
                                """, ("$at", DateTime.UtcNow.ToString("O")), ("$entity", GenesisEntity), ("$action", GenesisAction),
            ("$older", older.ToString(CultureInfo.InvariantCulture)));
        Seal(transaction);
        transaction.Commit();
    }

    /// <summary>
    /// Gives a hash to every entry after the newest hashed one, in ID order: the entry just written, and any pulled by sync
    /// meanwhile. Inside the caller's transaction.
    /// </summary>
    internal static void Seal(SqliteTransaction transaction)
    {
        var last = Db.Query(transaction, "SELECT ID, Hash FROM AuditLog WHERE Hash IS NOT NULL ORDER BY ID DESC LIMIT 1",
            r => (Id: r.GetInt64(0), Hash: r.GetString(1))).FirstOrDefault();
        var previous = last.Hash ?? string.Empty;
        // Before any entry has a hash the chain starts at its genesis entry, so older entries stay outside it.
        if (last.Hash is null)
            last.Id = Db.Query(transaction, "SELECT MIN(ID) - 1 FROM AuditLog WHERE Entity = $e AND Action = $a",
                r => r.IsDBNull(0) ? 0L : r.GetInt64(0), ("$e", GenesisEntity), ("$a", GenesisAction)).FirstOrDefault();
        var pending = Db.Query(transaction, $"{RowSql} WHERE ID > $id AND Hash IS NULL ORDER BY ID", ReadRow, ("$id", last.Id));
        foreach (var row in pending)
        {
            previous = HashOf(previous, row.Canonical);
            Db.Execute(transaction, "UPDATE AuditLog SET Hash = $h WHERE ID = $id", ("$h", previous), ("$id", row.Id));
        }
    }

    /// <summary>Checks the whole chain, first sealing entries that arrived by sync since the last write.</summary>
    public static AuditChainResult Verify()
    {
        using var connection = Db.Open();
        using (var transaction = connection.BeginTransaction())
        {
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM AuditLog WHERE Hash IS NOT NULL") > 0) Seal(transaction);
            transaction.Commit();
        }

        var first = Db.Query(connection, "SELECT MIN(ID) FROM AuditLog WHERE Hash IS NOT NULL", r => r.IsDBNull(0) ? (long?)null : r.GetInt64(0)).FirstOrDefault();
        if (first is null)
            return new AuditChainResult(0, Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog"), null, null, null);
        var start = first.Value;
        var legacy = Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog WHERE ID < $id", ("$id", start));
        var previous = string.Empty;
        long count = 0;
        foreach (var row in Db.Query(connection, $"{RowSql} WHERE ID >= $id ORDER BY ID", ReadRow, ("$id", start)))
        {
            if (row.Hash is null) return new AuditChainResult(count, legacy, row.Id, "its hash is missing.", previous);
            var expected = HashOf(previous, row.Canonical);
            if (!string.Equals(expected, row.Hash, StringComparison.Ordinal))
                return new AuditChainResult(count, legacy, row.Id, "it was changed, or an entry before it was changed, removed or inserted.", previous);
            previous = expected;
            count++;
        }

        return new AuditChainResult(count, legacy, null, null, previous);
    }
}
