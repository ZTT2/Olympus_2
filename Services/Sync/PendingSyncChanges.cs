using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>
/// Which records changed on this computer and are not on the sync service yet (the Not synced badge): a read of the outbox
/// (<c>SyncOutbox</c>, pending or held back), taken once per list refresh. Read only: it never writes the outbox or decides
/// what a run sends. Empty while the signed-in account does not sync here (standalone: the triggers still fill the outbox,
/// but nothing is ever "not synced"). Each table's ids are read on first use and kept for the life of this snapshot; a page
/// takes a new one when it reloads (after a save) and when <see cref="Changed"/> says a run finished.
/// </summary>
public sealed class PendingSyncChanges
{
    /// <summary>The tooltip of every Not synced badge.</summary>
    public const string ToolTip = "Changed on this computer; not sent to the sync service yet";

    /// <summary>The badge's word.</summary>
    public const string Label = "Not synced";

    /// <summary>Nothing pending: sync is not set up here.</summary>
    public static PendingSyncChanges None { get; } = new(null);

    private readonly string? _connectionString;
    private readonly Dictionary<string, IReadOnlySet<long>> _ids = new(StringComparer.OrdinalIgnoreCase);

    private PendingSyncChanges(string? connectionString) => _connectionString = connectionString;

    static PendingSyncChanges()
    {
        AppSync.Scheduler.RunFinished += _ => NotifyChanged();
        AppSync.StatusChanged += NotifyChanged;
    }

    /// <summary>True when sync is set up for the signed-in account, so badges may show.</summary>
    public bool IsActive => _connectionString is not null;

    /// <summary>The signed-in account's snapshot (<see cref="None"/> in standalone mode).</summary>
    public static PendingSyncChanges Read() => For(GlobalConfig.currentUser, GlobalConfig.ConnectionString);

    /// <summary>The snapshot for <paramref name="user"/>: <see cref="None"/> unless that account syncs here.</summary>
    public static PendingSyncChanges For(User? user, string connectionString)
    {
        var isSetUp = SetUpForTests.Value ?? AppSyncSetup.IsSetUpFor;
        return isSetUp(user, connectionString) ? new PendingSyncChanges(connectionString) : None;
    }

    /// <summary>Test seam: whether an account syncs here (the real check needs a service address and a device token).</summary>
    internal static readonly AsyncLocal<Func<User?, string, bool>?> SetUpForTests = new();

    /// <summary>The local ids of <paramref name="table"/>'s records waiting in the outbox; empty for a table that is not a synced record.</summary>
    public IReadOnlySet<long> PendingIds(string table)
    {
        if (_connectionString is null) return Empty;
        lock (_ids)
        {
            if (_ids.TryGetValue(table, out var known)) return known;
        }

        var ids = ReadIds(_connectionString, table);
        lock (_ids) _ids[table] = ids;
        return ids;
    }

    /// <summary>Reads <paramref name="tables"/> now (a page's background load), so the rows built later read no database.</summary>
    public PendingSyncChanges Preload(IEnumerable<string> tables)
    {
        foreach (var table in tables) PendingIds(table);
        return this;
    }

    /// <summary>True when the record with this local id has a change not sent yet.</summary>
    public bool IsPending(string table, long? id) => id is { } value && PendingIds(table).Contains(value);

    private static readonly IReadOnlySet<long> Empty = new HashSet<long>();

    private static IReadOnlySet<long> ReadIds(string connectionString, string table)
    {
        // Only catalogue record tables, by their catalogue name: the name goes into the SQL.
        if (SyncSchema.Find(table) is not { IsRecord: true, LocalKeyColumn: { } key } def) return Empty;
        try
        {
            using var connection = Db.Open(connectionString);
            if (!Db.TableExists(connection, "SyncOutbox") || !Db.HasColumn(connection, def.Name, SyncSchema.UidColumn)) return Empty;
            return new HashSet<long>(Db.Query(connection,
                $"SELECT t.{key} FROM {def.Name} t JOIN SyncOutbox o ON o.TableName = $t AND o.RowUid = t.{SyncSchema.UidColumn} WHERE typeof(t.{key}) = 'integer'",
                r => r.GetInt64(0), ("$t", def.Name)));
        }
        catch (Exception e) when (e is SqliteException or IOException or CryptographicException)
        {
            LogService.Warn($"Sync: could not read the changes not sent yet of {def.Name}", e);
            return Empty;
        }
    }

    /// <summary>
    /// How many changes Sync Now would send for <paramref name="account"/>: its own pending outbox rows and unnamed ones (the
    /// packer's rule, <see cref="SyncPacker.OwnRows"/>). 0 when it cannot be read.
    /// </summary>
    public static int CountWaiting(string connectionString, string? account)
    {
        try
        {
            using var connection = Db.Open(connectionString);
            if (!Db.TableExists(connection, "SyncOutbox")) return 0;
            return (int)Db.ScalarLong(connection, "SELECT COUNT(*) FROM SyncOutbox WHERE State = 'Pending'" + SyncPacker.OwnRows(account),
                ("$a", account));
        }
        catch (Exception e) when (e is SqliteException or IOException or CryptographicException)
        {
            LogService.Warn("Sync: could not count the changes waiting", e);
            return 0;
        }
    }

    /// <summary>
    /// Raised (on any thread) when what is pending may have changed outside a page's own saves: a sync run finished, the set-up
    /// changed. Pages take a new snapshot and show their badges again (<c>PendingSyncWatcher</c>).
    /// </summary>
    public static event Action? Changed;

    public static void NotifyChanged() => Changed?.Invoke();
}
