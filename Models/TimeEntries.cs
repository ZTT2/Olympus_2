using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// Time spent on one part of a record: a span of seconds that started at <see cref="StartedDate"/>. <see cref="Part"/> names the part
/// (a section of a test session, a stage of a visit) and is null for the record as a whole.
/// </summary>
public sealed record TimeEntry(int Id, string EntityTable, string EntityUid, string? Part, DateTime StartedDate, int Seconds, string? AddedBy);

/// <summary>One span measured by a <see cref="TimeTracker"/>, not stored yet.</summary>
public sealed record TimeSpanEntry(string? Part, DateTime Started, int Seconds);

/// <summary>
/// Time entries on any record (shared block 20; table <c>TimeEntries</c>, synced, staff only): how long was spent on a record and on each
/// of its parts. A record is named by its table and its sync Uid, as <see cref="RecordAttachments"/> does, so the link is the same on
/// every installation. First user: the testing dialog's test timer (TST.03, the test session and its sections); the visit header time
/// tracker, Test Suites "typical minutes" and the Dashboard read the same rows. The owner of a record calls <see cref="DeleteFor"/>
/// when it deletes the record.
/// </summary>
public static class TimeEntries
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TimeEntries (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   EntityTable  TEXT NOT NULL,
                                   EntityUid  TEXT NOT NULL,
                                   Part  TEXT,
                                   StartedDate  TEXT NOT NULL,
                                   Seconds  INTEGER NOT NULL,
                                   AddedBy  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_TimeEntries_Entity ON TimeEntries(EntityTable, EntityUid);
                               """);
    }

    /// <summary>The longest span one entry may hold (a forgotten timer must not count a week).</summary>
    public const int MaxSeconds = 12 * 3600;

    /// <summary>
    /// Starts the part of an entry that says when a test was open in the testing dialog (Q19, <c>VisitTests</c>) and not how long was worked:
    /// the test timer may have run over the same minutes, so every total leaves these out.
    /// </summary>
    public const string OpenTestPrefix = "open:";

    /// <summary>SQL: an entry that counts as time worked. <paramref name="alias"/> is the table's alias with its dot, or empty.</summary>
    internal static string Worked(string alias = "") => $"({alias}Part IS NULL OR {alias}Part NOT LIKE '{OpenTestPrefix}%')";

    private static bool IsWorked(TimeEntry entry) => entry.Part?.StartsWith(OpenTestPrefix, StringComparison.Ordinal) != true;

    /// <summary>The synced table's name as the schema writes it; refused when it is not a synced record table.</summary>
    private static string TableOf(string table) =>
        SyncSchema.Find(table) is { IsRecord: true } synced ? synced.Name : throw new ArgumentException($"'{table}' is not a record table.", nameof(table));

    private static TimeEntry Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Str(1) ?? string.Empty, r.Str(2) ?? string.Empty, r.Str(3), r.Date(4) ?? DateTime.MinValue, r.Int(5) ?? 0, r.Str(6));

    private const string Columns = "ID, EntityTable, EntityUid, Part, StartedDate, Seconds, AddedBy";

    /// <summary>The entries of the record <paramref name="table"/> #<paramref name="id"/>, oldest first (empty when it does not exist).</summary>
    public static List<TimeEntry> For(string table, int id)
    {
        using var connection = Db.Open();
        var name = TableOf(table);
        if (!Db.TableExists(connection, "TimeEntries")) return new List<TimeEntry>();
        var uid = Db.Query(connection, $"SELECT Uid FROM \"{name}\" WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault();
        if (uid is null) return new List<TimeEntry>();
        return Db.Query(connection, $"SELECT {Columns} FROM TimeEntries WHERE EntityTable = $t AND EntityUid = $u ORDER BY StartedDate, ID",
            Read, ("$t", name), ("$u", uid));
    }

    /// <summary>
    /// Stores the spans for the record <paramref name="table"/> #<paramref name="id"/> in one transaction: spans of 0 seconds are left out,
    /// longer ones are cut to <see cref="MaxSeconds"/>. Returns how many were stored. Refused for a record that does not exist.
    /// </summary>
    public static int Add(string table, int id, IEnumerable<TimeSpanEntry> spans)
    {
        ClientAccess.EnsureCanEdit();
        var list = spans.Where(s => s.Seconds > 0).ToList();
        if (list.Count == 0) return 0;
        var name = TableOf(table);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var uid = Db.Query(transaction, $"SELECT Uid FROM \"{name}\" WHERE ID = $id", r => r.Str(0), ("$id", id)).FirstOrDefault()
                  ?? throw new InvalidOperationException("That record no longer exists.");
        foreach (var span in list)
            Db.Insert(transaction, """
                                   INSERT INTO TimeEntries (EntityTable, EntityUid, Part, StartedDate, Seconds, AddedBy)
                                   VALUES ($t, $u, $p, $s, $n, $by)
                                   """, ("$t", name), ("$u", uid), ("$p", span.Part.NullIfBlank()), ("$s", span.Started),
                ("$n", Math.Min(span.Seconds, MaxSeconds)), ("$by", GlobalConfig.currentUser?.DisplayName));
        transaction.Commit();
        return list.Count;
    }

    /// <summary>Seconds per part (null part as ""), in the order each part first appears.</summary>
    public static IReadOnlyList<(string Part, int Seconds)> ByPart(IEnumerable<TimeEntry> entries) =>
        entries.Where(IsWorked).GroupBy(e => e.Part ?? string.Empty).Select(g => (g.Key, g.Sum(e => e.Seconds))).ToList();

    /// <summary>
    /// The typical (median) total time of the records of <paramref name="table"/> named by <paramref name="ids"/> that have entries, in
    /// minutes (rounded), or null when none has. Test Suites "typical minutes" and the visit planner ask this of earlier records.
    /// </summary>
    public static int? TypicalMinutes(string table, IEnumerable<int> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return null;
        var name = TableOf(table);
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "TimeEntries")) return null;
        var idList = string.Join(",", list.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var totals = Db.Query(connection, $"""
                                           SELECT SUM(e.Seconds) FROM "{name}" r JOIN TimeEntries e ON e.EntityTable = $t AND e.EntityUid = r.Uid
                                           WHERE r.ID IN ({idList}) AND {Worked("e.")} GROUP BY r.ID
                                           """, r => r.Int(0) ?? 0, ("$t", name));
        return Median(totals) is { } seconds ? (int)Math.Round(seconds / 60.0) : null;
    }

    /// <summary>The median of the values, or null for none.</summary>
    public static double? Median(IReadOnlyCollection<int> values)
    {
        if (values.Count == 0) return null;
        var sorted = values.OrderBy(v => v).ToList();
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }

    /// <summary>"1 h 05 min", "12 min", "40 s".</summary>
    public static string Text(int seconds)
    {
        if (seconds < 60) return $"{Math.Max(0, seconds)} s";
        var minutes = seconds / 60;
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60:00} min";
    }

    /// <summary>
    /// Removes the entries of the records of <paramref name="table"/> that match <paramref name="where"/> (over that table's columns),
    /// inside the caller's transaction and before it deletes the records.
    /// </summary>
    public static void DeleteFor(SqliteTransaction transaction, string table, string where, params (string Name, object? Value)[] parameters)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'TimeEntries'") == 0) return;
        var name = TableOf(table);
        Db.Execute(transaction, $"""
                                 DELETE FROM TimeEntries WHERE EntityTable = '{name}' AND EntityUid IN (SELECT Uid FROM "{name}" WHERE {where})
                                 """, parameters);
    }
}

/// <summary>
/// A running clock over the parts of one piece of work (shared block 20, pure): <see cref="Switch"/> starts timing a part (and stops the
/// last), <see cref="Pause"/> stops. Each stretch becomes a <see cref="TimeSpanEntry"/>; <see cref="Drain"/> hands over the stretches not
/// stored yet. The clock is passed in, so tests need no waiting.
/// </summary>
public sealed class TimeTracker
{
    private readonly List<TimeSpanEntry> _pending = new();
    private readonly Dictionary<string, int> _stored = new(StringComparer.Ordinal);
    private DateTime? _since;

    /// <summary>The part being timed now (null while paused, or for the record as a whole).</summary>
    public string? Part { get; private set; }

    public bool IsRunning => _since is not null;

    /// <summary>Seconds already counted per part before this tracker started (the stored entries).</summary>
    public void Seed(IEnumerable<(string Part, int Seconds)> stored)
    {
        foreach (var (part, seconds) in stored) _stored[part] = _stored.GetValueOrDefault(part) + seconds;
    }

    /// <summary>Starts timing <paramref name="part"/> at <paramref name="now"/>; the part timed until then gets its stretch.</summary>
    public void Switch(string? part, DateTime now)
    {
        Close(now);
        Part = part;
        _since = now;
    }

    /// <summary>Stops the clock; the part timed until then gets its stretch.</summary>
    public void Pause(DateTime now)
    {
        Close(now);
        _since = null;
    }

    private void Close(DateTime now)
    {
        if (_since is not { } since) return;
        var seconds = (int)Math.Max(0, (now - since).TotalSeconds);
        if (seconds > 0) _pending.Add(new TimeSpanEntry(Part, since, seconds));
        _since = now;
    }

    /// <summary>Seconds on <paramref name="part"/> (stored, pending and running).</summary>
    public int Seconds(string? part, DateTime now)
    {
        var key = part ?? string.Empty;
        var total = _stored.GetValueOrDefault(key) + _pending.Where(p => (p.Part ?? string.Empty) == key).Sum(p => p.Seconds);
        if (_since is { } since && (Part ?? string.Empty) == key) total += (int)Math.Max(0, (now - since).TotalSeconds);
        return total;
    }

    /// <summary>Seconds on every part together.</summary>
    public int Total(DateTime now)
    {
        var total = _stored.Values.Sum() + _pending.Sum(p => p.Seconds);
        if (_since is { } since) total += (int)Math.Max(0, (now - since).TotalSeconds);
        return total;
    }

    /// <summary>Seconds per part (stored, pending and running), in first-seen order.</summary>
    public IReadOnlyList<(string Part, int Seconds)> ByPart(DateTime now)
    {
        var parts = _stored.Keys.Concat(_pending.Select(p => p.Part ?? string.Empty)).Concat(Part is null && _since is null ? [] : [Part ?? string.Empty])
            .Distinct().ToList();
        return parts.Select(p => (p, Seconds(p.Length == 0 ? null : p, now))).Where(x => x.Item2 > 0).ToList();
    }

    /// <summary>
    /// The stretches not stored yet (the running one is cut at <paramref name="now"/> and goes on): the caller stores them, and they
    /// then count as stored.
    /// </summary>
    public IReadOnlyList<TimeSpanEntry> Drain(DateTime now)
    {
        Close(now);
        var drained = _pending.ToList();
        foreach (var span in drained) _stored[span.Part ?? string.Empty] = _stored.GetValueOrDefault(span.Part ?? string.Empty) + span.Seconds;
        _pending.Clear();
        return drained;
    }
}
