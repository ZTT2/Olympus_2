using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

/// <summary>One worker's badge dose for one period (Q45). Confidential: never shown outside <see cref="BadgeResults"/>'s own checks.</summary>
public sealed record BadgeResult(int Id, int SiteId, DateTime PeriodStart, DateTime PeriodEnd, string WearerName, string? BadgeNumber, string? WearerGroup,
    double? DeepMsv, double? ShallowMsv, double? LensMsv, DateTime? Imported, string? ImportedBy, string? SourceFile, string ReviewState, string? ReviewedBy, DateTime? ReviewedDate,
    string? ReviewNote)
{
    public string PeriodText => $"{PeriodStart:d MMM yyyy} to {PeriodEnd:d MMM yyyy}";

    public string ReviewText => ReviewState switch { BadgeResults.Reviewed => "Reviewed", BadgeResults.ReportedToRso => "Reported to the RSO", _ => "Not reviewed" };
}

/// <summary>A result with the level it reached.</summary>
public sealed record BadgeLine(BadgeResult Result, BadgeLevel Level)
{
    public bool NeedsReview => Level != BadgeLevel.Below && string.IsNullOrEmpty(Result.ReviewState);

    public string LevelText => Level switch { BadgeLevel.Level2 => "Over Level II", BadgeLevel.Level1 => "Over Level I", _ => "" };
}

/// <summary>
/// Staff badge results (Q45; table <c>BadgeResults</c>, synced). The doses of a client's workers are confidential personal data: administrators, and the physicist who is the site's
/// primary physicist (<c>Sites.Owner</c>), read and write them; no other account does, here or on the sync service (<c>ComplianceReadCheck</c>, <c>ComplianceWriteCheck</c>). A
/// site without a primary physicist is for administrators only. Nothing here reaches a search, a notice, a schedule or an export that others read, and the audit trail names a period and a
/// count, never a person or a dose. The review marks (<see cref="Reviewed"/>, <see cref="ReportedToRso"/>) are kept by the service when an edit comes from an older version.
/// </summary>
public static class BadgeResults
{
    public const string Reviewed = "Reviewed", ReportedToRso = "ReportedToRso";

    public const string Refusal = "Badge doses are confidential. Only administrators and the site's primary physicist can open them.";

    public const string AuditEntity = "BadgeResults";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS BadgeResults (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   PeriodStart  TEXT NOT NULL,
                                   PeriodEnd  TEXT NOT NULL,
                                   WearerName  TEXT NOT NULL,
                                   BadgeNumber  TEXT,
                                   WearerGroup  TEXT,
                                   DeepMsv  REAL,
                                   ShallowMsv  REAL,
                                   LensMsv  REAL,
                                   ImportedDate  TEXT,
                                   ImportedBy  TEXT,
                                   SourceFile  TEXT,
                                   ReviewState  TEXT,
                                   ReviewedBy  TEXT,
                                   ReviewedDate  TEXT,
                                   ReviewNote  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_BadgeResults_Site ON BadgeResults(SiteID, PeriodStart);
                               """);
    }

    // ---- who may

    /// <summary>True when <paramref name="user"/> may read and write the badge results of the site whose primary physicist is <paramref name="siteOwner"/>.</summary>
    public static bool MayOpen(User? user, string? siteOwner) =>
        user is not null && (user.IsAdministrator || (user.AccessLevel == AccessLevels.Physicist && ComplianceWrites.SamePerson(siteOwner, user.DisplayName)));

    private static string? OwnerOf(SqliteConnection connection, int siteId) =>
        Db.Query(connection, "SELECT Owner FROM Sites WHERE ID = $s", r => r.Str(0), ("$s", siteId)).FirstOrDefault();

    /// <summary>The ids of the sites in use (not archived or merged) whose badge results <paramref name="user"/> may open, so every number on a page follows what the account may see.</summary>
    public static HashSet<int> OpenableSites(User? user)
    {
        if (user is null || !(user.IsAdministrator || user.AccessLevel == AccessLevels.Physicist)) return [];
        return Db.Query($"SELECT s.ID, s.Owner FROM Sites s WHERE {LiveRecords.Site("s")}", r => (Id: r.Int(0) ?? 0, Owner: r.Str(1)))
            .Where(s => MayOpen(user, s.Owner)).Select(s => s.Id).ToHashSet();
    }

    private static void EnsureMay(SqliteConnection connection, User? user, int siteId)
    {
        ClientAccess.EnsureCanEdit(user);
        if (!MayOpen(user, OwnerOf(connection, siteId))) throw new UnauthorizedAccessException(Refusal);
    }

    // ---- reading

    private const string Columns = "ID, SiteID, PeriodStart, PeriodEnd, WearerName, BadgeNumber, WearerGroup, DeepMsv, ShallowMsv, LensMsv, ImportedDate, ImportedBy, SourceFile, ReviewState, ReviewedBy, ReviewedDate, ReviewNote";

    private static BadgeResult Read(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Date(2) ?? DateTime.MinValue, r.Date(3) ?? DateTime.MinValue, r.Str(4) ?? "", r.Str(5), r.Str(6), r.Real(7), r.Real(8), r.Real(9), r.Date(10), r.Str(11), r.Str(12),
            r.Str(13) ?? "", r.Str(14), r.Date(15), r.Str(16));

    /// <summary>The results of the sites <paramref name="user"/> may open (all of them, or one site), newest period first, each with its level. Others get an empty list.</summary>
    public static List<BadgeLine> For(User? user, int? siteId = null, IReadOnlySet<int>? siteFilter = null)
    {
        var open = OpenableSites(user);
        if (siteId is { } only) open.IntersectWith([only]);
        if (siteFilter is not null) open.IntersectWith(siteFilter);
        if (open.Count == 0) return [];
        var levels = BadgeLevels.Current();
        var rows = Db.Query($"SELECT {Columns} FROM BadgeResults WHERE SiteID IN ({string.Join(",", open.Select(i => i.ToString(CultureInfo.InvariantCulture)))}) ORDER BY PeriodStart DESC, WearerName", Read);
        return rows.Select(r => new BadgeLine(r, levels.Judge(r.DeepMsv, r.ShallowMsv, r.LensMsv))).ToList();
    }

    /// <summary>How many results reached a level and are not reviewed yet, per site, for the sites the account may open: counts only, never a name or a dose (Needs attention, the bell).</summary>
    public static Dictionary<int, int> UnreviewedCounts(User? user, IReadOnlySet<int>? siteFilter = null) =>
        For(user, null, siteFilter).Where(l => l.NeedsReview).GroupBy(l => l.Result.SiteId).ToDictionary(g => g.Key, g => g.Count());

    // ---- writing

    public static string? Problem(string? name, DateTime? start, DateTime? end, double? deep, double? shallow, double? lens)
    {
        if (string.IsNullOrWhiteSpace(name)) return "The result has no name.";
        if (start is null || end is null) return "The result has no period.";
        if (end.Value < start.Value) return "The period ends before it starts.";
        if (deep is null && shallow is null && lens is null) return "The result has no dose.";
        foreach (var dose in new[] { deep, shallow, lens })
            if (dose is < 0 or > ComplianceWrites.MaxDoseMsv || dose is { } d && double.IsNaN(d)) return "A dose must be from 0 to " + ComplianceWrites.MaxDoseMsv.ToString("0", CultureInfo.CurrentCulture) + " mSv.";
        return null;
    }

    /// <summary>Adds results of one site (all or nothing). The audit entry names the site and the period and the count, never a person or a dose. Returns the results added.</summary>
    public static int Add(User? user, int siteId, IReadOnlyList<BadgeResult> results, string? sourceFile, DateTime now)
    {
        if (results.Count == 0) return 0;
        using var connection = Db.Open();
        EnsureMay(connection, user, siteId);
        foreach (var r in results)
            if (Problem(r.WearerName, r.PeriodStart, r.PeriodEnd, r.DeepMsv, r.ShallowMsv, r.LensMsv) is { } problem) throw new ArgumentException(problem);
        using var transaction = Db.BeginWrite(connection);
        foreach (var r in results)
            Db.Insert(transaction, """
                                   INSERT INTO BadgeResults (SiteID, PeriodStart, PeriodEnd, WearerName, BadgeNumber, WearerGroup, DeepMsv, ShallowMsv, LensMsv, ImportedDate, ImportedBy, SourceFile, ReviewState)
                                   VALUES ($s, $ps, $pe, $n, $b, $g, $d, $sh, $l, $now, $by, $src, '')
                                   """,
                ("$s", siteId), ("$ps", r.PeriodStart.ToIsoDay()), ("$pe", r.PeriodEnd.ToIsoDay()), ("$n", r.WearerName.Trim()), ("$b", r.BadgeNumber.NullIfBlank()), ("$g", r.WearerGroup.NullIfBlank()),
                ("$d", r.DeepMsv), ("$sh", r.ShallowMsv), ("$l", r.LensMsv), ("$now", now.ToString("o", CultureInfo.InvariantCulture)), ("$by", user!.DisplayName), ("$src", sourceFile.NullIfBlank()));
        var start = results.Min(r => r.PeriodStart);
        var end = results.Max(r => r.PeriodEnd);
        AuditTrail.Record(transaction, AuditEntity, siteId.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Results", null, $"{results.Count} badge result{(results.Count == 1 ? "" : "s")}, {start:yyyy-MM-dd} to {end:yyyy-MM-dd}");
        transaction.Commit();
        return results.Count;
    }

    /// <summary>
    /// Marks one result Reviewed or ReportedToRso (empty clears the mark), with the reviewer and the day. Only the review columns change; the doses and the name stay as they are.
    /// </summary>
    public static void Review(User? user, int id, string state, string? note)
    {
        if (state is not ("" or Reviewed or ReportedToRso)) throw new ArgumentException("Choose Reviewed or Reported to the RSO.");
        using var connection = Db.Open();
        var siteId = Db.Query(connection, "SELECT SiteID FROM BadgeResults WHERE ID = $id", r => r.Int(0), ("$id", id)).FirstOrDefault() ?? throw new InvalidOperationException("That result no longer exists.");
        EnsureMay(connection, user, siteId);
        using var transaction = Db.BeginWrite(connection);
        var before = Db.QueryFirst(transaction, "SELECT ReviewState FROM BadgeResults WHERE ID = $id", r => r.Str(0), ("$id", id)) ?? "";
        Db.Execute(transaction, "UPDATE BadgeResults SET ReviewState = $s, ReviewedBy = $by, ReviewedDate = $d, ReviewNote = $n WHERE ID = $id",
            ("$s", state), ("$by", state.Length == 0 ? null : user!.DisplayName), ("$d", state.Length == 0 ? null : DateTime.Today.ToIsoDay()), ("$n", note.NullIfBlank()), ("$id", id));
        AuditTrail.Record(transaction, AuditEntity, siteId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Review", before.Length == 0 ? "not reviewed" : "reviewed", state.Length == 0 ? "not reviewed" : state);
        transaction.Commit();
    }

    /// <summary>Deletes the results of one site whose period starts from <paramref name="from"/> and ends by <paramref name="to"/> (an import taken back).</summary>
    public static int DeletePeriod(User? user, int siteId, DateTime from, DateTime to)
    {
        using var connection = Db.Open();
        EnsureMay(connection, user, siteId);
        using var transaction = Db.BeginWrite(connection);
        var count = Db.Execute(transaction, "DELETE FROM BadgeResults WHERE SiteID = $s AND PeriodStart >= $f AND PeriodEnd <= $t", ("$s", siteId), ("$f", from.ToIsoDay()), ("$t", to.ToIsoDay()));
        if (count > 0) AuditTrail.Record(transaction, AuditEntity, siteId.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted, "Results", $"{count} badge results, {from:yyyy-MM-dd} to {to:yyyy-MM-dd}", null);
        transaction.Commit();
        return count;
    }
}
