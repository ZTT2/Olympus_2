using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Planning;

/// <summary>One staff account covering for another for a range of days (glossary: cover, Q16).</summary>
public sealed record WorkCoverEntry(int Id, int AwayUserId, string AwayName, int CoverUserId, string CoverName, DateTime From, DateTime To)
{
    public bool IsActiveOn(DateTime day) => day.Date >= From.Date && day.Date <= To.Date;
    public string DaysText => PlanningText.Range(From, To);
}

/// <summary>
/// Whose work an account sees as its own on a day beside its own: that of each colleague it covers for (Q16). Built when a list is
/// read; no record is rewritten, so everything goes back by itself after the last day, and work keeps the name of the person who does
/// it. Owners are compared by display name, as <c>Units.Owner</c> and <c>Sites.Owner</c> store them. It widens a list, never an access
/// right: callers still check the signed-in account's own role.
/// </summary>
public sealed class CoverSet
{
    public static CoverSet None { get; } = new(Array.Empty<WorkCoverEntry>());

    private readonly Dictionary<string, WorkCoverEntry> _byName;

    public CoverSet(IReadOnlyList<WorkCoverEntry> entries)
    {
        Entries = entries;
        _byName = entries.GroupBy(e => Key(e.AwayName)).ToDictionary(g => g.Key, g => g.First());
    }

    private static string Key(string name) => name.Trim().ToUpperInvariant();

    public IReadOnlyList<WorkCoverEntry> Entries { get; }
    public bool IsEmpty => Entries.Count == 0;
    public IReadOnlyList<string> Names => Entries.Select(e => e.AwayName).Distinct().ToList();
    public IReadOnlyList<int> UserIds => Entries.Select(e => e.AwayUserId).Distinct().ToList();

    /// <summary>True when the owner (a display name) is somebody this account covers for.</summary>
    public bool Covers(string? owner) => !string.IsNullOrWhiteSpace(owner) && _byName.ContainsKey(Key(owner));

    public bool Covers(int userId) => Entries.Any(e => e.AwayUserId == userId);

    /// <summary>"Cover for Dana Reyes" when the owner is covered, else null: the mark a list shows.</summary>
    public string? MarkFor(string? owner) =>
        !string.IsNullOrWhiteSpace(owner) && _byName.TryGetValue(Key(owner), out var e) ? MarkText(e.AwayName) : null;

    public string? MarkFor(int userId) => Entries.FirstOrDefault(e => e.AwayUserId == userId) is { } e ? MarkText(e.AwayName) : null;

    public static string MarkText(string name) => $"Cover for {name}";

    /// <summary>"You cover for Dana Reyes until Fri 25 Dec".</summary>
    public string? Summary => IsEmpty ? null
        : "You cover for " + string.Join(", ", Entries.Select(e => $"{e.AwayName} until {PlanningText.Day(e.To)}"));
}

/// <summary>
/// Cover for a colleague (table <c>WorkCover</c>, synced, staff only, Q16). The person who is away sets it, or an administrator for
/// anybody; the person who covers can't make itself the cover (also refused on the sync service, <c>PlanningWriteCheck</c>).
/// </summary>
public static class WorkCoverStore
{
    public const string Entity = "WorkCover";
    public const string OthersRefusal = "You can choose who covers for you. An administrator can set cover for a colleague.";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS WorkCover (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   AwayUserID  INTEGER,
                                   CoverUserID  INTEGER,
                                   FromDate  TEXT NOT NULL,
                                   ToDate  TEXT NOT NULL,
                                   CreatedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_WorkCover_Cover ON WorkCover(CoverUserID, ToDate);
                               """);
    }

    private const string Select = """
                                  SELECT c.ID, c.AwayUserID, a.FirstName, a.LastName, a.Username, c.CoverUserID, b.FirstName, b.LastName, b.Username, c.FromDate, c.ToDate
                                  FROM WorkCover c JOIN Users a ON a.ID = c.AwayUserID JOIN Users b ON b.ID = c.CoverUserID
                                  """;

    private static WorkCoverEntry Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, PlanningText.Name(r.Str(2), r.Str(3), r.Str(4)), r.Int(5) ?? 0, PlanningText.Name(r.Str(6), r.Str(7), r.Str(8)),
            r.Date(9) ?? DateTime.MinValue, r.Date(10) ?? DateTime.MinValue);

    /// <summary>Every cover that has not ended on <paramref name="today"/>, by first day.</summary>
    public static List<WorkCoverEntry> Current(DateTime today) =>
        Db.Query($"{Select} WHERE c.ToDate >= $d ORDER BY c.FromDate, c.ID", Read, ("$d", today.ToIsoDay()));

    /// <summary>Whom <paramref name="user"/> covers for on <paramref name="day"/>. Empty for a client or trainee account: cover is between staff.</summary>
    public static CoverSet For(User? user, DateTime day)
    {
        if (user?.UserId is not { } id || !user.CanUsePhysicistApplications) return CoverSet.None;
        try
        {
            var rows = Db.Query($"{Select} WHERE c.CoverUserID = $u AND c.FromDate <= $d AND c.ToDate >= $d ORDER BY c.ID", Read, ("$u", id), ("$d", day.ToIsoDay()));
            return rows.Count == 0 ? CoverSet.None : new CoverSet(rows);
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            return CoverSet.None;   // a database from before this version: nobody covers
        }
    }

    public static string? Problem(int? awayUserId, int? coverUserId, DateTime? from, DateTime? to) =>
        awayUserId is null ? "Choose who is away."
        : coverUserId is null ? "Choose who covers."
        : awayUserId == coverUserId ? "Choose a colleague: nobody covers for themselves."
        : from is null || to is null ? "Enter the first and the last day."
        : to.Value.Date < from.Value.Date ? "The last day can't be before the first day."
        : null;

    /// <summary>Adds a cover. Both accounts must be staff; the actor is the person who is away, or an administrator.</summary>
    public static int Add(int awayUserId, int coverUserId, DateTime from, DateTime to, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        if (!actor.IsAdministrator && actor.UserId != awayUserId) throw new UnauthorizedAccessException(OthersRefusal);
        if (Problem(awayUserId, coverUserId, from, to) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var away = StaffName(transaction, awayUserId);
        var cover = StaffName(transaction, coverUserId);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM WorkCover WHERE AwayUserID = $a AND CoverUserID = $c AND FromDate <= $t AND ToDate >= $f",
                ("$a", awayUserId), ("$c", coverUserId), ("$f", from.ToIsoDay()), ("$t", to.ToIsoDay())) > 0)
            throw new InvalidOperationException($"{cover} covers for {away} on some of those days already.");
        var id = (int)Db.Insert(transaction, "INSERT INTO WorkCover (AwayUserID, CoverUserID, FromDate, ToDate, CreatedDate) VALUES ($a, $c, $f, $t, $now)",
            ("$a", awayUserId), ("$c", coverUserId), ("$f", from.ToIsoDay()), ("$t", to.ToIsoDay()), ("$now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Cover", null, $"{cover} covers for {away}, {from.ToIsoDay()} to {to.ToIsoDay()}");
        transaction.Commit();
        return id;
    }

    /// <summary>Ends or cancels a cover at once (the person who is away, or an administrator).</summary>
    public static void Delete(int id, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var old = Db.Query(transaction, $"{Select} WHERE c.ID = $id", Read, ("$id", id)).FirstOrDefault();
        if (old is null) return;
        if (!actor.IsAdministrator && actor.UserId != old.AwayUserId) throw new UnauthorizedAccessException(OthersRefusal);
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Deleted, "Cover", $"{old.CoverName} covers for {old.AwayName}, {old.From.ToIsoDay()} to {old.To.ToIsoDay()}", null);
        Db.Execute(transaction, "DELETE FROM WorkCover WHERE ID = $id", ("$id", id));
        transaction.Commit();
    }

    /// <summary>Deletes the covers an account is part of, in the transaction that deletes the account.</summary>
    public static void ForgetUser(SqliteTransaction transaction, int userId) =>
        Db.Execute(transaction, "DELETE FROM WorkCover WHERE AwayUserID = $u OR CoverUserID = $u", ("$u", userId));

    private static string StaffName(SqliteTransaction transaction, int userId) =>
        Db.Query(transaction, "SELECT FirstName, LastName, Username FROM Users WHERE ID = $id AND (AccessLevel IS NULL OR AccessLevel < 2)",
            r => PlanningText.Name(r.Str(0), r.Str(1), r.Str(2)), ("$id", userId)).FirstOrDefault()
        ?? throw new InvalidOperationException("Cover is between two staff accounts.");

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
