using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

/// <summary>One logbook line of a trainee (Q98): a test they drafted, the signature it got and the hours recorded.</summary>
public sealed record LogbookEntry(int Id, int UserId, string SessionUid, string UnitLabel, string SiteName, string Modality, string TestType, DateTime TestDate, DateTime? Drafted,
    DateTime? Signed, string? SignedBy, double? Hours, string? HoursSource)
{
    public string HoursText => Hours is { } h ? $"{h.ToString("0.##", CultureInfo.CurrentCulture)} h" : "no time recorded";

    public string SignedText => Signed is { } s ? $"Signed {s:d MMM yyyy}" + (string.IsNullOrWhiteSpace(SignedBy) ? "" : $" by {SignedBy}") : "Not signed yet";
}

/// <summary>Hours by modality for one trainee's logbook; unrecorded lines are counted apart.</summary>
public sealed record LogbookTotal(string Modality, int Entries, int Signed, double Hours, int WithoutHours);

/// <summary>
/// The trainee logbook (Q98; table <c>LogbookEntries</c>, synced, owner = the trainee). A trainee pushes only their own test drafts; they do not pull them back, so staff
/// write the lines (<see cref="Refresh"/>, when staff open the logbook): one line per test a trainee drafted, with the signature the test got. Hours are never invented: they are the
/// sum of the test's own recorded time (<see cref="TimeEntries"/>); a test with no time recorded has no hours and says so. The trainee reads their own lines on the Logbook page,
/// and administrators read everyone's. Nobody else, clients included, reads them.
/// </summary>
public static class Logbook
{
    public const string Entity = "LogbookEntry";

    public const string HoursFromTimer = "Recorded test time";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS LogbookEntries (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   UserID  INTEGER NOT NULL,
                                   SessionUid  TEXT NOT NULL,
                                   UnitLabel  TEXT,
                                   SiteName  TEXT,
                                   Modality  TEXT,
                                   TestType  TEXT,
                                   TestDate  TEXT,
                                   DraftedDate  TEXT,
                                   SignedDate  TEXT,
                                   SignedBy  TEXT,
                                   Hours  REAL,
                                   HoursSource  TEXT,
                                   UNIQUE(UserID, SessionUid));
                               """);
    }

    private const string Columns = "ID, UserID, SessionUid, UnitLabel, SiteName, Modality, TestType, TestDate, DraftedDate, SignedDate, SignedBy, Hours, HoursSource";

    private static LogbookEntry Read(Microsoft.Data.Sqlite.SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Str(3) ?? "", r.Str(4) ?? "", r.Str(5) ?? "", r.Str(6) ?? "", r.Date(7) ?? DateTime.MinValue, r.Date(8), r.Date(9), r.Str(10), r.Real(11), r.Str(12));

    /// <summary>The lines of <paramref name="userId"/>, newest first. A trainee may ask only for their own; an administrator for anyone's.</summary>
    public static List<LogbookEntry> For(User? viewer, int userId)
    {
        if (viewer is null || !(viewer.IsAdministrator || viewer.UserId == userId)) throw new UnauthorizedAccessException("A logbook is read by its trainee and by administrators.");
        return Db.Query($"SELECT {Columns} FROM LogbookEntries WHERE UserID = $u ORDER BY TestDate DESC, ID DESC", Read, ("$u", userId));
    }

    /// <summary>Pure: totals by modality.</summary>
    public static List<LogbookTotal> Totals(IEnumerable<LogbookEntry> entries) =>
        entries.GroupBy(e => e.Modality).Select(g => new LogbookTotal(g.Key, g.Count(), g.Count(e => e.Signed is not null), g.Sum(e => e.Hours ?? 0), g.Count(e => e.Hours is null)))
            .OrderBy(t => t.Modality, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>
    /// Writes the lines for the tests every trainee drafted (<c>TestSessions.CreatedByUserID</c> a trainee), or brings the existing ones up to date (signature, hours): staff only.
    /// Hours are the sum of the session's recorded time; none recorded leaves Hours empty. Returns how many lines were added or changed. Writes only where something differs.
    /// </summary>
    public static int Refresh()
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        var sessions = Db.Query(connection, $"""
                                             SELECT s.ID, s.Uid, s.CreatedByUserID, IFNULL(u.SerialNumber, ''), IFNULL(st.SiteName, st.FacilityName), IFNULL(u.UnitType, s.UnitType), IFNULL(s.TestType, ''), s.TestDate,
                                                    s.CreatedDate, s.SignedDate, s.SignedBy
                                             FROM TestSessions s JOIN Users tu ON tu.ID = s.CreatedByUserID AND tu.AccessLevel = $trainee
                                                  LEFT JOIN Units u ON u.ID = s.UnitID LEFT JOIN Sites st ON st.ID = u.SiteID
                                             WHERE s.Uid IS NOT NULL
                                             """,
            r => (Id: r.Int(0) ?? 0, Uid: r.Str(1) ?? "", User: r.Int(2) ?? 0, Serial: r.Str(3) ?? "", Site: r.Str(4) ?? "", Modality: r.Str(5) ?? "", Type: r.Str(6) ?? "", Date: r.Date(7), Drafted: r.Date(8), Signed: r.Date(9), By: r.Str(10)),
            ("$trainee", AccessLevels.Trainee));
        var stored = Db.Query(connection, $"SELECT {Columns} FROM LogbookEntries", Read).ToDictionary(e => (e.UserId, e.SessionUid));
        var changed = 0;
        using var transaction = Db.BeginWrite(connection);
        foreach (var s in sessions)
        {
            var seconds = TimeEntries.For("TestSessions", s.Id).Sum(t => t.Seconds);
            double? hours = seconds > 0 ? Math.Round(seconds / 3600.0, 2) : null;
            var source = hours is null ? null : HoursFromTimer;
            var label = s.Serial.Length > 0 ? $"S/N {s.Serial}" : "(unit no longer exists)";
            if (stored.TryGetValue((s.User, s.Uid), out var old) && old.SignedBy == s.By && old.Signed?.Date == s.Signed?.Date && old.Hours == hours && old.Modality == s.Modality && old.TestType == s.Type) continue;
            var parameters = new (string, object?)[]
            {
                ("$u", s.User), ("$uid", s.Uid), ("$label", label), ("$site", s.Site), ("$mod", s.Modality), ("$type", s.Type), ("$date", s.Date?.ToIsoDay()), ("$drafted", s.Drafted?.ToIsoDay()),
                ("$signed", s.Signed?.ToIsoDay()), ("$by", s.By.NullIfBlank()), ("$h", hours), ("$src", source)
            };
            if (old is null)
                Db.Insert(transaction, "INSERT INTO LogbookEntries (UserID, SessionUid, UnitLabel, SiteName, Modality, TestType, TestDate, DraftedDate, SignedDate, SignedBy, Hours, HoursSource) VALUES ($u, $uid, $label, $site, $mod, $type, $date, $drafted, $signed, $by, $h, $src)", parameters);
            else
                Db.Execute(transaction, "UPDATE LogbookEntries SET UnitLabel = $label, SiteName = $site, Modality = $mod, TestType = $type, TestDate = $date, DraftedDate = $drafted, SignedDate = $signed, SignedBy = $by, Hours = $h, HoursSource = $src WHERE UserID = $u AND SessionUid = $uid", parameters);
            changed++;
        }

        if (changed > 0) AuditTrail.Record(transaction, Entity, "all", AuditTrail.Changed, "Logbook", null, $"{changed} line{(changed == 1 ? "" : "s")} brought up to date");
        transaction.Commit();
        return changed;
    }
}
