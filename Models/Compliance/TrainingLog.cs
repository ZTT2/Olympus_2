using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

/// <summary>Where a person's training stands on a day (Q46).</summary>
public enum TrainingState { Current, LapsesSoon, Lapsed }

public sealed record TrainingRecord(int Id, int SiteId, string PersonName, int? UserId, string Checklist, DateTime Trained, string? Trainer, DateTime? Expires, string? Notes)
{
    public TrainingState StateOn(DateTime today) =>
        Expires is not { } e ? TrainingState.Current : e.Date < today.Date ? TrainingState.Lapsed : (e.Date - today.Date).Days <= TrainingLog.SoonDays ? TrainingState.LapsesSoon : TrainingState.Current;

    public string StateText(DateTime today) => StateOn(today) switch
    {
        TrainingState.Lapsed => $"Lapsed {Expires:d MMM yyyy}",
        TrainingState.LapsesSoon => $"Lapses {Expires:d MMM yyyy}",
        _ => Expires is { } e ? $"Current until {e:d MMM yyyy}" : "Current, no end date"
    };
}

/// <summary>One name in the list offered at QC sign-off: whether the person is offered and, if not, why.</summary>
public sealed record OfferedPerson(string Name, bool IsOffered, string Reason);

/// <summary>The list for one site and checklist. <see cref="Enabled"/> is false until the site has at least one training record: then everybody is offered as before.</summary>
public sealed record OfferedPeople(bool Enabled, IReadOnlyList<OfferedPerson> People)
{
    public IEnumerable<OfferedPerson> Offered => People.Where(p => p.IsOffered);

    public IEnumerable<OfferedPerson> NotOffered => People.Where(p => !p.IsOffered);
}

/// <summary>
/// The site staff training log (Q46; table <c>TrainingRecords</c>, synced, staff only): who at a site is trained for which QC checklist, by whom, when, and when it
/// lapses. <see cref="OfferedFor"/> decides who the QC record's Done by list offers: it is off (nobody is dropped from any list) until the site has at least one training
/// record, so an update loses nobody. After that only people with current training for the checklist are offered; a lapsed or untrained person is shown with the reason, so a
/// gap is visible. A person may still be named by hand: the log guides, it never blocks a record.
/// </summary>
public static class TrainingLog
{
    public const int SoonDays = 30;

    public const string AllChecklists = "All checklists";

    public const string Entity = "TrainingRecord";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TrainingRecords (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   PersonName  TEXT NOT NULL,
                                   UserID  INTEGER,
                                   Checklist  TEXT NOT NULL,
                                   TrainedDate  TEXT NOT NULL,
                                   TrainerName  TEXT,
                                   ExpiresDate  TEXT,
                                   Notes  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_TrainingRecords_Site ON TrainingRecords(SiteID, PersonName);
                               """);
    }

    private static TrainingRecord Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Int(3), r.Str(4) ?? "", r.Date(5) ?? DateTime.MinValue, r.Str(6), r.Date(7), r.Str(8));

    private const string Columns = "ID, SiteID, PersonName, UserID, Checklist, TrainedDate, TrainerName, ExpiresDate, Notes";

    public static List<TrainingRecord> ForSite(int siteId)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query($"SELECT {Columns} FROM TrainingRecords WHERE SiteID = $s ORDER BY PersonName COLLATE NOCASE, Checklist COLLATE NOCASE, TrainedDate DESC", Read, ("$s", siteId));
    }

    /// <summary>The checklist names of the site's units (and the "All checklists" choice), for the editor's list.</summary>
    public static List<string> ChecklistNames(int siteId)
    {
        var names = Db.Query($"""
                              SELECT DISTINCT c.Name FROM QcChecks c JOIN Units u ON u.ID = c.UnitID WHERE u.SiteID = $s AND c.Active = 1 AND {LiveRecords.Unit("u")} ORDER BY c.Name COLLATE NOCASE
                              """, r => r.Str(0) ?? "", ("$s", siteId));
        return [AllChecklists, "Daily QC", "Weekly QC", .. names.Where(n => n.Length > 0)];
    }

    public static string? Problem(string? person, string? checklist, DateTime? trained, DateTime? expires) =>
        string.IsNullOrWhiteSpace(person) ? "Enter the person's name."
        : person.Trim().Length > 200 ? "Keep the name to 200 characters."
        : string.IsNullOrWhiteSpace(checklist) ? "Choose the checklist."
        : trained is null ? "Enter the day of the training."
        : trained.Value.Date > DateTime.Today ? "The training can't be in the future."
        : expires is { } e && e.Date < trained.Value.Date ? "The training can't lapse before it was given." : null;

    public static int Save(int id, int siteId, string? person, int? userId, string? checklist, DateTime? trained, string? trainer, DateTime? expires, string? notes)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(person, checklist, trained, expires) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var parameters = new (string, object?)[]
        {
            ("$s", siteId), ("$p", person!.Trim()), ("$u", userId), ("$c", checklist!.Trim()), ("$t", trained!.Value.ToIsoDay()), ("$tr", trainer.NullIfBlank()), ("$e", expires?.ToIsoDay()), ("$n", notes.NullIfBlank())
        };
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO TrainingRecords (SiteID, PersonName, UserID, Checklist, TrainedDate, TrainerName, ExpiresDate, Notes) VALUES ($s, $p, $u, $c, $t, $tr, $e, $n)", parameters);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Training", null, $"{person.Trim()}: {checklist.Trim()}");
        }
        else
        {
            Db.Execute(transaction, "UPDATE TrainingRecords SET PersonName = $p, UserID = $u, Checklist = $c, TrainedDate = $t, TrainerName = $tr, ExpiresDate = $e, Notes = $n WHERE ID = $id AND SiteID = $s", [.. parameters, ("$id", id)]);
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Training", null, $"{person.Trim()}: {checklist.Trim()}");
        }

        transaction.Commit();
        return id;
    }

    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        ClientAccess.EnsureAdministrator("Only an administrator deletes a training record.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var row = Db.QueryFirst(transaction, $"SELECT {Columns} FROM TrainingRecords WHERE ID = $id", Read, ("$id", id));
        if (row is null) return;
        Db.Execute(transaction, "DELETE FROM TrainingRecords WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Training", $"{row.PersonName}: {row.Checklist}", null);
        transaction.Commit();
    }

    /// <summary>True when a record covers the checklist asked for: the same name (ignoring case), or "All checklists". A null checklist asks for any.</summary>
    public static bool Covers(TrainingRecord record, string? checklist) =>
        checklist is null || record.Checklist.Norm() == AllChecklists.Norm() || record.Checklist.Norm() == checklist.Norm();

    /// <summary>
    /// Pure: who is offered at a site for a checklist on <paramref name="today"/>. No records at the site: <see cref="OfferedPeople.Enabled"/> is false and the list is empty
    /// (the caller offers what it offered before). Else every person with a record is listed; a person is offered when a record for the checklist is current, and
    /// otherwise carries the reason (lapsed on a day, or not trained for it).
    /// </summary>
    public static OfferedPeople OfferedFor(IReadOnlyList<TrainingRecord> siteRecords, string? checklist, DateTime today)
    {
        if (siteRecords.Count == 0) return new OfferedPeople(false, []);
        var people = new List<OfferedPerson>();
        foreach (var group in siteRecords.GroupBy(r => r.PersonName.Norm()).OrderBy(g => g.First().PersonName, StringComparer.CurrentCultureIgnoreCase))
        {
            var name = group.First().PersonName;
            var mine = group.Where(r => Covers(r, checklist)).ToList();
            if (mine.Any(r => r.StateOn(today) != TrainingState.Lapsed)) people.Add(new OfferedPerson(name, true, ""));
            else if (mine.Count > 0) people.Add(new OfferedPerson(name, false, $"Training for {checklist ?? mine[0].Checklist} lapsed {mine.Max(r => r.Expires!.Value):d MMM yyyy}"));
            else people.Add(new OfferedPerson(name, false, $"Not trained for {checklist ?? "this checklist"}"));
        }

        return new OfferedPeople(true, people);
    }

    /// <summary>Records that lapsed or lapse within <see cref="SoonDays"/> days at sites in use (archived sites and merged duplicates drop out), for Needs attention.</summary>
    public static (int Lapsed, int Soon) AttentionCounts(DateTime today, IReadOnlySet<int>? siteFilter = null)
    {
        var rows = Db.Query($"SELECT t.{Columns.Replace(", ", ", t.")} FROM TrainingRecords t JOIN Sites s ON s.ID = t.SiteID WHERE {LiveRecords.Site("s")}", Read)
            .Where(r => siteFilter is null || siteFilter.Contains(r.SiteId)).ToList();
        // A person with a newer current record for the same checklist is not lapsed.
        var lapsed = 0; var soon = 0;
        foreach (var group in rows.GroupBy(r => (r.SiteId, Person: r.PersonName.Norm(), Checklist: r.Checklist.Norm())))
        {
            var state = group.Select(r => r.StateOn(today)).Min();
            if (state == TrainingState.Lapsed) lapsed++;
            else if (state == TrainingState.LapsesSoon) soon++;
        }

        return (lapsed, soon);
    }
}
