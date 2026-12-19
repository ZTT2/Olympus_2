using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>Where one key, badge, fob or code of a site stands (B3.01): in the office, signed out, past its due-back day, or lost.</summary>
public enum KeyState { InOffice, Out, Overdue, Lost }

/// <summary>
/// One key, badge, fob or code the practice holds for a site (table <c>SiteKeys</c>): what it is, who has it now, the day it was signed out, the day it is due back,
/// the day it came back and the day it was reported lost. The secret itself (a door code's digits) is never stored here; the site's access card holds those.
/// </summary>
public sealed record SiteKey(int Id, int SiteId, string Kind, string Label, string? Identifier, int? HolderUserId, string? HolderName, DateTime? OutDate,
    DateTime? DueBack, DateTime? ReturnedDate, DateTime? LostDate, string? Notes)
{
    public string KindText => SiteKeys.KindText(Kind);

    public KeyState StateOn(DateTime today) =>
        LostDate is not null ? KeyState.Lost
        : OutDate is null || ReturnedDate is { } back && back.Date >= OutDate.Value.Date ? KeyState.InOffice
        : DueBack is { } due && due.Date < today.Date ? KeyState.Overdue
        : KeyState.Out;

    /// <summary>Days past the due-back day (0 when not overdue).</summary>
    public int DaysOverdue(DateTime today) => StateOn(today) == KeyState.Overdue ? (today.Date - DueBack!.Value.Date).Days : 0;

    /// <summary>"In the office", "Out with Dana Reyes since 3 Mar, due back 10 Mar", "Overdue: ...", "Lost 3 Mar".</summary>
    public string StateText(DateTime today)
    {
        var who = string.IsNullOrWhiteSpace(HolderName) ? "someone" : HolderName;
        string Day(DateTime d) => d.ToString("d MMM", CultureInfo.CurrentCulture);
        return StateOn(today) switch
        {
            KeyState.Lost => $"Lost {Day(LostDate!.Value)}" + (string.IsNullOrWhiteSpace(HolderName) ? "" : $", last held by {HolderName}"),
            KeyState.Overdue => $"Overdue: with {who} since {Day(OutDate!.Value)}, was due back {Day(DueBack!.Value)} ({DaysOverdue(today)} days)",
            KeyState.Out => $"Out with {who} since {Day(OutDate!.Value)}" + (DueBack is { } due ? $", due back {Day(due)}" : ""),
            _ => ReturnedDate is { } back ? $"In the office, back {Day(back)}" : "In the office"
        };
    }

    /// <summary>The pill's tone: lost or overdue Bad, out Info, in the office Ok.</summary>
    public string Tone(DateTime today) => StateOn(today) switch { KeyState.Lost or KeyState.Overdue => "Bad", KeyState.Out => "Info", _ => "Ok" };
}

/// <summary>
/// Keys and badges custody (B3.01; table <c>SiteKeys</c>, synced, staff only): the keys, badges, fobs and codes the practice holds for a site, who has each, the days it was
/// signed out and back, when it is due back, and whether it is lost. An item past its due-back day is overdue and shows in Do next on the Dashboard. Every change is
/// audited by item and label, never with a secret.
/// </summary>
public static class SiteKeys
{
    public const string Table = "SiteKeys", Entity = "SiteKey";

    public const int MaxLength = 200;

    public static readonly IReadOnlyList<(string Key, string Text)> Kinds =
        [("Key", "Key"), ("Badge", "Badge"), ("Fob", "Fob"), ("Code", "Code"), ("Other", "Other")];

    public static string KindText(string kind) => Kinds.FirstOrDefault(k => k.Key == kind).Text ?? kind;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS SiteKeys (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   Label  TEXT NOT NULL,
                                   Identifier  TEXT,
                                   HolderUserID  INTEGER,
                                   HolderName  TEXT,
                                   OutDate  TEXT,
                                   DueBackDate  TEXT,
                                   ReturnedDate  TEXT,
                                   LostDate  TEXT,
                                   Notes  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_SiteKeys_Site ON SiteKeys(SiteID);
                               """);
    }

    private const string Columns = "ID, SiteID, Kind, Label, Identifier, HolderUserID, HolderName, OutDate, DueBackDate, ReturnedDate, LostDate, Notes";

    private static SiteKey Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "Other", r.Str(3) ?? "", r.Str(4), r.Int(5), r.Str(6), r.Date(7), r.Date(8), r.Date(9), r.Date(10), r.Str(11));

    /// <summary>A site's items, the ones needing attention first (lost, overdue, out), then by label.</summary>
    public static List<SiteKey> ForSite(int siteId, DateTime today)
    {
        try
        {
            return Order(Db.Query($"SELECT {Columns} FROM SiteKeys WHERE SiteID = $s", Read, ("$s", siteId)), today);
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    private static List<SiteKey> Order(IEnumerable<SiteKey> keys, DateTime today) =>
        keys.OrderBy(k => k.StateOn(today) switch { KeyState.Lost => 0, KeyState.Overdue => 1, KeyState.Out => 2, _ => 3 })
            .ThenBy(k => k.Label, StringComparer.CurrentCultureIgnoreCase).ThenBy(k => k.Id).ToList();

    /// <summary>Every overdue item of the practice, with its site's name, most days overdue first (what Do next shows).</summary>
    public static List<(SiteKey Key, string Site)> Overdue(DateTime today)
    {
        try
        {
            return Db.Query($"SELECT {string.Join(", ", Columns.Split(", ").Select(c => "k." + c))}, IFNULL(s.SiteName, s.FacilityName) FROM SiteKeys k JOIN Sites s ON s.ID = k.SiteID WHERE {LiveRecords.Site("s")}",
                    r => (Key: Read(r), Site: r.Str(12) ?? "A site"))
                .Where(p => p.Key.StateOn(today) == KeyState.Overdue)
                .OrderByDescending(p => p.Key.DaysOverdue(today)).ThenBy(p => p.Key.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (SqliteException)
        {
            return [];
        }
    }

    public static string? Problem(string? kind, string? label, string? identifier) =>
        Kinds.All(k => k.Key != kind) ? "Choose the kind of item."
        : string.IsNullOrWhiteSpace(label) ? "Enter a name for it, such as \"MRI suite key\"."
        : label.Trim().Length > MaxLength || identifier?.Trim().Length > MaxLength ? $"Keep the name and the tag number to {MaxLength} characters."
        : null;

    /// <summary>What stops signing an item out, or null: a holder, and a due-back day that is not before today.</summary>
    public static string? SignOutProblem(SiteKey? key, string? holder, DateTime? dueBack, DateTime today) =>
        key is null ? "That item no longer exists."
        : key.LostDate is not null ? "This item is marked lost. Mark it found first."
        : string.IsNullOrWhiteSpace(holder) ? "Choose who takes it."
        : dueBack is { } due && due.Date < today.Date ? "The due-back day can't be before today."
        : null;

    public static int Save(int id, int siteId, string kind, string? label, string? identifier, string? notes)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(kind, label, identifier) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var parameters = new (string, object?)[] { ("$s", siteId), ("$k", kind), ("$l", label!.Trim()), ("$i", identifier.NullIfBlank()), ("$n", notes.NullIfBlank()) };
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO SiteKeys (SiteID, Kind, Label, Identifier, Notes) VALUES ($s, $k, $l, $i, $n)", parameters);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Item", null, $"{KindText(kind)} {label.Trim()}");
        }
        else
        {
            Db.Execute(transaction, "UPDATE SiteKeys SET Kind = $k, Label = $l, Identifier = $i, Notes = $n WHERE ID = $id AND SiteID = $s", [.. parameters, ("$id", id)]);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Item", null, $"{KindText(kind)} {label.Trim()}");
        }

        transaction.Commit();
        return id;
    }

    /// <summary>Signs an item out to a person (a staff account, or a name typed for someone else) with the day it is due back.</summary>
    public static void SignOut(int id, int? holderUserId, string holderName, DateTime? dueBack, DateTime today)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var key = Db.QueryFirst(transaction, $"SELECT {Columns} FROM SiteKeys WHERE ID = $id", Read, ("$id", id));
        if (SignOutProblem(key, holderName, dueBack, today) is { } problem) throw new InvalidOperationException(problem);
        Db.Execute(transaction, "UPDATE SiteKeys SET HolderUserID = $u, HolderName = $h, OutDate = $o, DueBackDate = $d, ReturnedDate = NULL WHERE ID = $id",
            ("$u", holderUserId), ("$h", holderName.Trim()), ("$o", today.ToIsoDay()), ("$d", dueBack?.ToIsoDay()), ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "SignedOut", null, $"{key!.Label} to {holderName.Trim()}");
        transaction.Commit();
    }

    /// <summary>Takes an item back: it is in the office again and nobody holds it.</summary>
    public static void Return(int id, DateTime today)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var key = Db.QueryFirst(transaction, $"SELECT {Columns} FROM SiteKeys WHERE ID = $id", Read, ("$id", id));
        if (key is null) return;
        Db.Execute(transaction, "UPDATE SiteKeys SET ReturnedDate = $r, LostDate = NULL WHERE ID = $id", ("$r", today.ToIsoDay()), ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Returned", key.HolderName, $"{key.Label} back {today.ToIsoDay()}");
        transaction.Commit();
    }

    /// <summary>Marks an item lost (<paramref name="lost"/> true) or found again (false: it is in the office, nobody holds it).</summary>
    public static void SetLost(int id, bool lost, DateTime today)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var key = Db.QueryFirst(transaction, $"SELECT {Columns} FROM SiteKeys WHERE ID = $id", Read, ("$id", id));
        if (key is null) return;
        if (lost) Db.Execute(transaction, "UPDATE SiteKeys SET LostDate = $d WHERE ID = $id", ("$d", today.ToIsoDay()), ("$id", id));
        else Db.Execute(transaction, "UPDATE SiteKeys SET LostDate = NULL, ReturnedDate = $d WHERE ID = $id", ("$d", today.ToIsoDay()), ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Lost", lost ? null : today.ToIsoDay(), lost ? today.ToIsoDay() : null);
        transaction.Commit();
    }

    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var key = Db.QueryFirst(transaction, $"SELECT {Columns} FROM SiteKeys WHERE ID = $id", Read, ("$id", id));
        if (key is null) return;
        Db.Execute(transaction, "DELETE FROM SiteKeys WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Item", $"{key.KindText} {key.Label}", null);
        transaction.Commit();
    }

    /// <summary>Removes a deleted site's items inside the caller's transaction.</summary>
    public static void DeleteForSite(SqliteTransaction transaction, int siteId)
    {
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SiteKeys'") > 0)
            Db.Execute(transaction, "DELETE FROM SiteKeys WHERE SiteID = $s", ("$s", siteId));
    }
}
