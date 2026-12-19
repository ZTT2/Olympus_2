using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Webhooks;

/// <summary>
/// A webhook as the administrator's list shows it: never its secret, and its address as <c>https://host/…</c> only (a path or query may
/// hold the receiver's own key). <see cref="Dropped"/>: events it did not get (paused, or its queue full). <see cref="Stopped"/>: the
/// administrator who added it can no longer sign in as one, so it gets nothing.
/// </summary>
public sealed record WebhookInfo(string Id, string Name, string Url, IReadOnlyList<string> Events, string CreatedBy, DateTimeOffset CreatedAt, int Failures,
    DateTimeOffset? PausedAt, int Waiting, int Dropped, bool Stopped);

/// <summary>A delivery waiting to be sent.</summary>
public sealed record WebhookDelivery(string Id, string HookId, string Event, string Body, int Attempts);

/// <summary>
/// The webhooks and their deliveries (B3.30), in service-only tables that never sync: <c>Webhooks</c> (events, and the address and
/// signing secret encrypted with the service's data-protection keys, as the mail passwords are), <c>WebhookDeliveries</c> (the
/// queue), <c>WebhookState</c> (how far the event pass has read the row store) and <c>WebhookSeen</c> (each record's event
/// goes out once; kept <see cref="KeepSeenDays"/> days). A hook works only while the administrator who added it may still sign in
/// as one. A paused hook drops the events that come meanwhile (counted in <c>Dropped</c>); nothing is sent on resume.
/// </summary>
public sealed class WebhookStore
{
    public const string SecretPrefix = "whsec_";
    public const int MaxHooks = 20;
    public const int MaxNameLength = 80;

    /// <summary>A hook with this many waiting deliveries gets no new ones until the queue drains (the drop is logged).</summary>
    public const int MaxWaitingPerHook = 500;

    /// <summary>How long a record's "gone out" mark is kept: an event about a record changed again after it may go out again.</summary>
    public const int KeepSeenDays = 365;

    public const string Schema = """
        CREATE TABLE IF NOT EXISTS Webhooks (
            Id TEXT PRIMARY KEY,
            Name TEXT NOT NULL,
            Url TEXT NOT NULL,
            Events TEXT NOT NULL,
            Secret TEXT NOT NULL,
            CreatedBy TEXT NOT NULL,
            CreatedAt TEXT NOT NULL,
            Failures INTEGER NOT NULL DEFAULT 0,
            PausedAt TEXT NULL,
            Dropped INTEGER NOT NULL DEFAULT 0
        );
        CREATE TABLE IF NOT EXISTS WebhookDeliveries (
            Id TEXT PRIMARY KEY,
            HookId TEXT NOT NULL REFERENCES Webhooks (Id) ON DELETE CASCADE,
            Event TEXT NOT NULL,
            Body TEXT NOT NULL,
            Attempts INTEGER NOT NULL DEFAULT 0,
            NextAttemptAt TEXT NOT NULL,
            CreatedAt TEXT NOT NULL,
            DeliveredAt TEXT NULL,
            GaveUpAt TEXT NULL,
            LastStatus INTEGER NULL
        );
        CREATE INDEX IF NOT EXISTS IX_WebhookDeliveries_Waiting ON WebhookDeliveries (NextAttemptAt) WHERE DeliveredAt IS NULL AND GaveUpAt IS NULL;
        CREATE TABLE IF NOT EXISTS WebhookState (
            Id INTEGER PRIMARY KEY,
            Cursor INTEGER NOT NULL
        );
        CREATE TABLE IF NOT EXISTS WebhookSeen (
            Uid TEXT NOT NULL,
            Event TEXT NOT NULL,
            SeenAt TEXT NOT NULL,
            PRIMARY KEY (Uid, Event)
        );
        """;

    private readonly SqliteDatabase _db;
    private readonly TimeProvider _time;
    private readonly IDataProtector _protector;
    private readonly AccountStore _accounts;

    public WebhookStore(SqliteDatabase db, TimeProvider time, IDataProtectionProvider protection, AccountStore accounts)
    {
        _db = db;
        _time = time;
        _accounts = accounts;
        _protector = protection.CreateProtector("Olympus.SyncService.WebhookSecrets.v1");
    }

    /// <summary>Adds a hook; returns its id and its signing secret, shown once. Null when <see cref="MaxHooks"/> exist.</summary>
    public (string Id, string Secret)? Add(string name, string url, IReadOnlyCollection<string> events, string createdBy)
    {
        var secret = SecretPrefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var id = Guid.NewGuid().ToString("N");
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        if (Scalar(connection, transaction, "SELECT COUNT(*) FROM Webhooks") >= MaxHooks) return null;
        Execute(connection, transaction, "INSERT INTO Webhooks (Id, Name, Url, Events, Secret, CreatedBy, CreatedAt) VALUES ($id, $n, $u, $e, $s, $by, $at)",
            ("$id", id), ("$n", name), ("$u", _protector.Protect(url)), ("$e", string.Join(",", events)), ("$s", _protector.Protect(secret)), ("$by", createdBy),
            ("$at", SqliteDatabase.ToText(_time.GetUtcNow())));
        transaction.Commit();
        return (id, secret);
    }

    public IReadOnlyList<WebhookInfo> List()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT h.Id, h.Name, h.Url, h.Events, h.CreatedBy, h.CreatedAt, h.Failures, h.PausedAt,
                   (SELECT COUNT(*) FROM WebhookDeliveries d WHERE d.HookId = h.Id AND d.DeliveredAt IS NULL AND d.GaveUpAt IS NULL), h.Dropped
            FROM Webhooks h ORDER BY h.CreatedAt
            """;
        using var r = command.ExecuteReader();
        var list = new List<WebhookInfo>();
        while (r.Read())
            list.Add(new WebhookInfo(r.GetString(0), r.GetString(1), Shown(r.GetString(2)), WebhookEvents.Parse(r.GetString(3)), r.GetString(4),
                SqliteDatabase.FromText(r.GetString(5)), r.GetInt32(6), r.IsDBNull(7) ? null : SqliteDatabase.FromText(r.GetString(7)), r.GetInt32(8),
                r.GetInt32(9), !CreatorMaySend(r.GetString(4))));
        return list;
    }

    /// <summary>The address as the list shows it: scheme and host only.</summary>
    private string Shown(string stored) =>
        Open(stored) is { } url && Uri.TryCreate(url, UriKind.Absolute, out var uri) ? $"{uri.Scheme}://{uri.Host}/…" : "(address unreadable: add the hook again)";

    private string? Open(string stored)
    {
        try
        {
            return _protector.Unprotect(stored);
        }
        catch (CryptographicException)
        {
            return null;   // the keys were lost (a restore on a new server): the hook is added again
        }
    }

    /// <summary>True while the administrator who added the hook may still sign in as an administrator.</summary>
    private bool CreatorMaySend(string createdBy) =>
        _accounts.FindByUid(createdBy) is { } creator && creator.CanSignIn(_time.GetUtcNow()) && creator.AccessLevel == AccessLevel.Administrator;

    /// <summary>Removes the hook and its queue. False when there is none.</summary>
    public bool Remove(string id)
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        Execute(connection, transaction, "DELETE FROM WebhookDeliveries WHERE HookId = $id", ("$id", id));
        var removed = Execute(connection, transaction, "DELETE FROM Webhooks WHERE Id = $id", ("$id", id)) > 0;
        transaction.Commit();
        return removed;
    }

    /// <summary>Starts a paused hook again with no failures counted. False when there is none.</summary>
    public bool Resume(string id) => Run("UPDATE Webhooks SET PausedAt = NULL, Failures = 0 WHERE Id = $id", ("$id", id)) > 0;

    /// <summary>The hook's address and secret for a delivery; null when it was removed, is paused or its creator is no longer an administrator.</summary>
    internal (Uri Url, string Secret)? Target(string hookId)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Url, Secret, CreatedBy FROM Webhooks WHERE Id = $id AND PausedAt IS NULL";
        command.Parameters.AddWithValue("$id", hookId);
        using var r = command.ExecuteReader();
        if (!r.Read() || !CreatorMaySend(r.GetString(2))) return null;
        return Open(r.GetString(0)) is { } url && Open(r.GetString(1)) is { } secret && Uri.TryCreate(url, UriKind.Absolute, out var uri) ? (uri, secret) : null;
    }

    /// <summary>The hooks that want the event and whose creator is still an administrator, paused or not (a paused one counts the drop).</summary>
    internal IReadOnlyList<(string Id, bool Paused)> HooksFor(string eventName) =>
        List().Where(h => !h.Stopped && h.Events.Contains(eventName)).Select(h => (h.Id, h.PausedAt is not null)).ToList();

    /// <summary>How far the event pass has read; null before its first pass.</summary>
    internal long? Cursor()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Cursor FROM WebhookState WHERE Id = 1";
        return command.ExecuteScalar() is long cursor ? cursor : null;
    }

    internal void SetCursor(long cursor)
    {
        if (Run("UPDATE WebhookState SET Cursor = $c WHERE Id = 1", ("$c", cursor)) == 0)
            Run("INSERT INTO WebhookState (Id, Cursor) VALUES (1, $c)", ("$c", cursor));
    }

    /// <summary>Marks the record's event as gone out; false when it had been already, so nothing is queued twice.</summary>
    internal bool MarkSeen(SqliteConnection connection, SqliteTransaction transaction, string uid, string eventName)
    {
        if (Scalar(connection, transaction, "SELECT COUNT(*) FROM WebhookSeen WHERE Uid = $u AND Event = $e", ("$u", uid), ("$e", eventName)) > 0) return false;
        Execute(connection, transaction, "INSERT INTO WebhookSeen (Uid, Event, SeenAt) VALUES ($u, $e, $at)", ("$u", uid), ("$e", eventName),
            ("$at", SqliteDatabase.ToText(_time.GetUtcNow())));
        return true;
    }

    /// <summary>
    /// Queues one event for the hooks. A paused hook, or one whose queue is full, gets none: the drop is counted on the hook. Returns
    /// how many were queued and the hooks that dropped it.
    /// </summary>
    internal (int Queued, IReadOnlyList<string> Dropped) Enqueue(string uid, string eventName, Func<string, string> body, IReadOnlyList<(string Id, bool Paused)> hooks)
    {
        var now = SqliteDatabase.ToText(_time.GetUtcNow());
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        if (!MarkSeen(connection, transaction, uid, eventName)) return (0, []);
        var queued = 0;
        var dropped = new List<string>();
        foreach (var (hook, paused) in hooks)
        {
            if (paused || Scalar(connection, transaction, "SELECT COUNT(*) FROM WebhookDeliveries WHERE HookId = $h AND DeliveredAt IS NULL AND GaveUpAt IS NULL",
                    ("$h", hook)) >= MaxWaitingPerHook)
            {
                Execute(connection, transaction, "UPDATE Webhooks SET Dropped = Dropped + 1 WHERE Id = $h", ("$h", hook));
                dropped.Add(hook);
                continue;
            }

            var id = Guid.NewGuid().ToString("N");
            Execute(connection, transaction,
                "INSERT INTO WebhookDeliveries (Id, HookId, Event, Body, NextAttemptAt, CreatedAt) VALUES ($id, $h, $e, $b, $at, $at)",
                ("$id", id), ("$h", hook), ("$e", eventName), ("$b", body(id)), ("$at", now));
            queued++;
        }

        transaction.Commit();
        return (queued, dropped);
    }

    /// <summary>The deliveries due now, oldest first, at most <paramref name="limit"/>.</summary>
    internal IReadOnlyList<WebhookDelivery> Due(int limit)
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT d.Id, d.HookId, d.Event, d.Body, d.Attempts FROM WebhookDeliveries d JOIN Webhooks h ON h.Id = d.HookId
            WHERE d.DeliveredAt IS NULL AND d.GaveUpAt IS NULL AND d.NextAttemptAt <= $now AND h.PausedAt IS NULL
            ORDER BY d.CreatedAt LIMIT $limit
            """;
        command.Parameters.AddWithValue("$now", SqliteDatabase.ToText(_time.GetUtcNow()));
        command.Parameters.AddWithValue("$limit", limit);
        using var r = command.ExecuteReader();
        var list = new List<WebhookDelivery>();
        while (r.Read()) list.Add(new WebhookDelivery(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4)));
        return list;
    }

    internal void Delivered(WebhookDelivery delivery, int status)
    {
        var now = SqliteDatabase.ToText(_time.GetUtcNow());
        Run("UPDATE WebhookDeliveries SET DeliveredAt = $at, Attempts = Attempts + 1, LastStatus = $s WHERE Id = $id", ("$id", delivery.Id), ("$at", now), ("$s", status));
        Run("UPDATE Webhooks SET Failures = 0 WHERE Id = $h", ("$h", delivery.HookId));
    }

    /// <summary>
    /// A failed attempt: tried again after <paramref name="retryAfter"/>, or given up when null. The hook's failures in a row are
    /// counted; at <paramref name="pauseAfter"/> the hook is paused until an administrator resumes it. True when it was paused now.
    /// </summary>
    internal bool Failed(WebhookDelivery delivery, int? status, TimeSpan? retryAfter, int pauseAfter)
    {
        var now = _time.GetUtcNow();
        if (retryAfter is { } wait)
            Run("UPDATE WebhookDeliveries SET Attempts = Attempts + 1, LastStatus = $s, NextAttemptAt = $next WHERE Id = $id",
                ("$id", delivery.Id), ("$s", status), ("$next", SqliteDatabase.ToText(now + wait)));
        else
            Run("UPDATE WebhookDeliveries SET Attempts = Attempts + 1, LastStatus = $s, GaveUpAt = $at WHERE Id = $id",
                ("$id", delivery.Id), ("$s", status), ("$at", SqliteDatabase.ToText(now)));
        Run("UPDATE Webhooks SET Failures = Failures + 1 WHERE Id = $h", ("$h", delivery.HookId));
        return Run("UPDATE Webhooks SET PausedAt = $at WHERE Id = $h AND PausedAt IS NULL AND Failures >= $n",
            ("$h", delivery.HookId), ("$at", SqliteDatabase.ToText(now)), ("$n", pauseAfter)) > 0;
    }

    /// <summary>Removes sent and given-up deliveries older than <paramref name="days"/>, and "gone out" marks older than <see cref="KeepSeenDays"/>.</summary>
    internal void Prune(int days)
    {
        Run("DELETE FROM WebhookDeliveries WHERE (DeliveredAt IS NOT NULL OR GaveUpAt IS NOT NULL) AND CreatedAt < $before",
            ("$before", SqliteDatabase.ToText(_time.GetUtcNow().AddDays(-days))));
        Run("DELETE FROM WebhookSeen WHERE SeenAt < $before", ("$before", SqliteDatabase.ToText(_time.GetUtcNow().AddDays(-KeepSeenDays))));
    }

    /// <summary>How many "gone out" marks are kept (tests).</summary>
    public long SeenCount()
    {
        using var connection = _db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM WebhookSeen";
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private int Run(string sql, params (string Name, object? Value)[] parameters)
    {
        using var connection = _db.Open();
        return Execute(connection, null, sql, parameters);
    }

    private static int Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection connection, SqliteTransaction transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }
}
