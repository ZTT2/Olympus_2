using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Testing;

/// <summary>
/// How a follow-up is tracked beyond its severity and owner (the follow-up ideas wave): the day it should be fixed by (FUP.01; null
/// = the severity's default), what it waits on with a reminder day (FUP.03), its clinical impact with a note (FUP.08) and the
/// follow-up it is grouped under as one root cause (FUP.04). Staff only: hidden from client accounts.
/// </summary>
public sealed record FollowUpTracking(
    DateTime? DueDate,
    string? WaitingOn,
    DateTime? RemindDate,
    string? ClinicalImpact,
    string? ClinicalImpactNote,
    int? RootCauseId,
    string? WaitingNote = null)
{
    public static FollowUpTracking None { get; } = new(null, null, null, null, null, null);

    /// <summary>Waiting on something (a <see cref="WaitingReasons"/> reason is set).</summary>
    public bool IsWaiting => !string.IsNullOrWhiteSpace(WaitingOn);
}

/// <summary>The default fix-by days of each severity (FUP.01): fixed for the practice, like the escalation limits.</summary>
public static class FollowUpDue
{
    public const int CriticalDays = 7, MajorDays = 30, MinorDays = 90;

    /// <summary>Days from opening to the default fix-by day of a follow-up of <paramref name="severity"/>.</summary>
    public static int DefaultDays(string? severity) => severity switch
    {
        TestIssues.Critical => CriticalDays,
        TestIssues.Minor => MinorDays,
        _ => MajorDays
    };

    /// <summary>The fix-by day: the one set on the follow-up, else the local day it opened plus its severity's default.</summary>
    public static DateTime DueOf(TestIssue issue) =>
        issue.Track.DueDate?.Date ?? issue.OpenedDate.ToLocalTime().Date.AddDays(DefaultDays(issue.Severity));
}

/// <summary>Whether the unit stays in clinical use while the follow-up is open (FUP.08).</summary>
public static class ClinicalImpacts
{
    public const string NoRestriction = "No restriction", Restricted = "Use with restriction", RemoveFromUse = "Remove from use";

    public static readonly IReadOnlyList<string> All = new[] { NoRestriction, Restricted, RemoveFromUse };
}

public static partial class TestIssues
{
    /// <summary>The tracking columns of a list read (after <see cref="ResponseColumns"/>), read by <see cref="ReadTracking"/>.</summary>
    internal const string TrackingColumns = "i.DueDate, i.WaitingOn, i.RemindDate, i.ClinicalImpact, i.ClinicalImpactNote, i.RootCauseID, i.WaitingNote";

    private static void EnsureTrackingColumns(SqliteConnection connection) =>
        Db.EnsureColumns(connection, "TestIssues", ("DueDate", "TEXT"), ("WaitingOn", "TEXT"), ("RemindDate", "TEXT"),
            ("ClinicalImpact", "TEXT"), ("ClinicalImpactNote", "TEXT"), ("RootCauseID", "INTEGER"), ("WaitingNote", "TEXT"));

    internal static FollowUpTracking? ReadTracking(SqliteDataReader r, int first) => r.FieldCount > first + 6
        ? new FollowUpTracking(r.Date(first), r.Str(first + 1), r.Date(first + 2), r.Str(first + 3), r.Str(first + 4), r.Int(first + 5), r.Str(first + 6))
        : null;

    private static FollowUpTracking StoredTracking(SqliteTransaction transaction, int issueId) =>
        Db.Query(transaction, $"SELECT {TrackingColumns} FROM TestIssues i WHERE i.ID = $id", r => ReadTracking(r, 0), ("$id", issueId))
            .FirstOrDefault() ?? FollowUpTracking.None;

    private static string? Day(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Writes the tracking fields of one follow-up with an audit row per change, inside the caller's transaction.</summary>
    private static void WriteTracking(SqliteTransaction transaction, int issueId, FollowUpTracking tracking)
    {
        if (tracking.WaitingOn.NullIfBlank() is { } reason && !WaitingReasons.IsKnown(reason))
            throw new ArgumentException($"Unknown waiting reason '{reason}'.", nameof(tracking));
        if (tracking.ClinicalImpact.NullIfBlank() is { } impact && !ClinicalImpacts.All.Contains(impact))
            throw new ArgumentException($"Unknown clinical impact '{impact}'.", nameof(tracking));
        if (tracking.RootCauseId == issueId) throw new ArgumentException("A follow-up can't be its own root cause.", nameof(tracking));
        var old = StoredTracking(transaction, issueId);
        var waiting = tracking.WaitingOn.NullIfBlank();
        var remind = waiting is null ? null : tracking.RemindDate?.Date;
        var waitingNote = waiting is null ? null : tracking.WaitingNote.NullIfBlank()?.Trim();
        Db.Execute(transaction, """
                                UPDATE TestIssues SET DueDate = $due, WaitingOn = $wait, RemindDate = $remind, ClinicalImpact = $impact,
                                                      ClinicalImpactNote = $note, RootCauseID = $root, WaitingNote = $wnote
                                WHERE ID = $id
                                """,
            ("$due", Day(tracking.DueDate)), ("$wait", waiting), ("$remind", Day(remind)), ("$impact", tracking.ClinicalImpact.NullIfBlank()),
            ("$note", tracking.ClinicalImpactNote.NullIfBlank()), ("$root", tracking.RootCauseId), ("$wnote", waitingNote), ("$id", issueId));
        AuditTrail.RecordChanges(transaction, Entity, issueId.ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
        {
            ("DueDate", Day(old.DueDate), Day(tracking.DueDate)),
            ("WaitingOn", old.WaitingOn, waiting),
            ("WaitingNote", old.WaitingNote, waitingNote),
            ("RemindDate", Day(old.RemindDate), Day(remind)),
            ("ClinicalImpact", old.ClinicalImpact, tracking.ClinicalImpact.NullIfBlank()),
            ("ClinicalImpactNote", old.ClinicalImpactNote, tracking.ClinicalImpactNote.NullIfBlank()),
            ("RootCause", old.RootCauseId?.ToString(CultureInfo.InvariantCulture), tracking.RootCauseId?.ToString(CultureInfo.InvariantCulture)),
        });
    }

    /// <summary>
    /// The tracking fields of several follow-ups in one write (the board's moves, grouping, their Undo): each gets its own,
    /// with its audit rows. Refused as a whole when one follow-up no longer exists.
    /// </summary>
    public static void UpdateTrackingMany(IReadOnlyList<(int Id, FollowUpTracking Tracking)> changes)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var (id, tracking) in changes)
        {
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestIssues WHERE ID = $id", ("$id", id)) == 0)
                throw new InvalidOperationException("One of those follow-ups no longer exists.");
            WriteTracking(transaction, id, tracking);
        }

        transaction.Commit();
    }

    /// <summary>
    /// Closes several open follow-ups with one resolution (FUP.18, and a root cause with its linked follow-ups, FUP.04). Refused
    /// as a whole when one is already resolved or gone.
    /// </summary>
    public static void ResolveMany(IReadOnlyCollection<int> issueIds, string resolution, DateTime now)
    {
        ClientAccess.EnsureCanEdit();
        if (string.IsNullOrWhiteSpace(resolution)) throw new ArgumentException("Describe how the fault was fixed.", nameof(resolution));
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var id in issueIds.Distinct())
        {
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestIssues WHERE ID = $id AND ResolvedDate IS NULL", ("$id", id)) == 0)
                throw new InvalidOperationException("One of those follow-ups is already resolved or no longer exists.");
            Db.Execute(transaction, "UPDATE TestIssues SET ResolvedDate = $d, Resolution = $r WHERE ID = $id",
                ("$d", now), ("$r", resolution.Trim()), ("$id", id));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                "ResolvedDate", null, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), now);
        }

        transaction.Commit();
    }

    /// <summary>Opens several resolved follow-ups again (the Undo of <see cref="ResolveMany"/>); those already open are left.</summary>
    public static void ReopenMany(IReadOnlyCollection<int> issueIds)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var id in issueIds.Distinct())
        {
            if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestIssues WHERE ID = $id AND ResolvedDate IS NOT NULL", ("$id", id)) == 0) continue;
            Db.Execute(transaction, "UPDATE TestIssues SET ResolvedDate = NULL, Resolution = NULL WHERE ID = $id", ("$id", id));
            AuditTrail.Record(transaction, Entity, id.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed,
                "ResolvedDate", "resolved", null, DateTime.UtcNow);
        }

        transaction.Commit();
    }

    /// <summary>The test follow-ups of every unit (open and resolved): id, unit, test id, session and the day opened.</summary>
    private static List<(int Id, int Unit, string TestId, int Session, DateTime Opened)> TestFailures() => Db.Query("""
        SELECT i.ID, s.UnitID, i.TestID, i.SessionID, i.OpenedDate
        FROM TestIssues i JOIN TestSessions s ON s.ID = i.SessionID
        WHERE i.SessionID > 0 AND i.VerificationID IS NULL
        """, r => (r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? string.Empty, r.Int(3) ?? 0, r.Date(4) ?? DateTime.MinValue));

    /// <summary>
    /// The repeat failures (FUP.05): for each test follow-up whose test failed on the same unit in an earlier session, the latest
    /// earlier day it opened and how many earlier failures there are.
    /// </summary>
    public static Dictionary<int, RepeatFailure> RepeatFailures()
    {
        var result = new Dictionary<int, RepeatFailure>();
        foreach (var group in TestFailures().GroupBy(f => (f.Unit, Test: f.TestId.ToUpperInvariant())))
        {
            var list = group.OrderBy(f => f.Opened).ThenBy(f => f.Id).ToList();
            for (var i = 1; i < list.Count; i++)
            {
                var earlier = list.Take(i).Where(f => f.Session != list[i].Session).ToList();
                if (earlier.Count > 0) result[list[i].Id] = new RepeatFailure(earlier[^1].Opened, earlier.Count, earlier.Select(e => e.Id).ToList());
            }
        }

        return result;
    }

    /// <summary>
    /// Earlier resolutions to offer as snippets in the Resolve box (FUP.07): typed ones (not the "Retest passed" text) of the same
    /// test first, then of the same modality, newest first, each text once.
    /// </summary>
    public static List<string> PastResolutions(string testId, string? modality, int exceptIssueId, int max = 5)
    {
        var rows = Db.Query("""
            SELECT i.Resolution, i.TestID, u.Modality
            FROM TestIssues i
            JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL
            JOIN Units u ON u.ID = s.UnitID
            WHERE i.ResolvedDate IS NOT NULL AND i.Resolution IS NOT NULL AND TRIM(i.Resolution) <> '' AND i.ID <> $id
              AND (i.TestID = $t OR u.Modality = $m)
            ORDER BY i.ResolvedDate DESC, i.ID DESC
            LIMIT 200
            """, r => (Text: r.Str(0) ?? string.Empty, Test: r.Str(1), Modality: r.Str(2)), ("$id", exceptIssueId), ("$t", testId), ("$m", modality));
        return rows.Where(r => !r.Text.StartsWith(RetestPassedPrefix, StringComparison.Ordinal))
            .OrderBy(r => string.Equals(r.Test, testId, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .Select(r => r.Text.Trim())
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Take(max)
            .ToList();
    }

    /// <summary>
    /// The open test follow-ups whose test a later signed test of the same unit passed (FUP.13; every result of that test Pass),
    /// with the earliest such test's date, even when it was not run as a linked retest.
    /// </summary>
    public static Dictionary<int, DateTime> PassedSince() => Db.Query("""
        SELECT i.ID, MIN(later.TestDate)
        FROM TestIssues i
        JOIN TestSessions s ON s.ID = i.SessionID
        JOIN TestSessions later ON later.UnitID = s.UnitID AND later.ID <> s.ID AND later.TestDate > s.TestDate AND later.SignedDate IS NOT NULL
        WHERE i.ResolvedDate IS NULL AND i.SessionID > 0 AND i.VerificationID IS NULL
          AND EXISTS (SELECT 1 FROM TestResults t WHERE t.SessionID = later.ID AND t.TestID = i.TestID AND t.Status = $pass)
          AND NOT EXISTS (SELECT 1 FROM TestResults t WHERE t.SessionID = later.ID AND t.TestID = i.TestID AND t.Status <> $pass)
        GROUP BY i.ID
        """, r => (Id: r.Int(0) ?? 0, Date: r.Date(1)), ("$pass", TestStatus.Pass))
        .Where(r => r.Date is not null).ToDictionary(r => r.Id, r => r.Date!.Value);

    /// <summary>
    /// The failed result behind a test follow-up (FUP.02, the client notice): measured value, unit, limits and the test's date and
    /// type; null for a shielding verification's or a QC follow-up, or a result that is gone.
    /// </summary>
    public static FollowUpResultFacts? ResultFacts(int issueId) => Db.Query("""
        SELECT t.ResultValue, t.ResultUnit, t.LimitMin, t.LimitMax, t.Decimals, s.TestDate, s.TestType
        FROM TestIssues i
        JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL
        JOIN TestResults t ON t.SessionID = i.SessionID AND t.TestID = i.TestID
        WHERE i.ID = $id
        ORDER BY CASE WHEN t.Status = 'Fail' THEN 0 ELSE 1 END, t.SortOrder
        LIMIT 1
        """, r => new FollowUpResultFacts(r.Real(0), r.Str(1), r.Real(2), r.Real(3), r.Int(4) ?? 2, r.Date(5), r.Str(6)), ("$id", issueId))
        .FirstOrDefault();

    /// <summary>
    /// The shortfall sentence of a failed shielding verification barrier's follow-up (SHD.11): what was measured against what was
    /// specified and the stock lead sheet that covers it; null for any other follow-up, a void's, or when the numbers are missing.
    /// </summary>
    public static string? VerificationShortfall(int issueId)
    {
        var row = Db.Query("SELECT VerificationID, TestID FROM TestIssues WHERE ID = $id AND VerificationID IS NOT NULL",
            r => (Verification: r.Int(0), TestId: r.Str(1)), ("$id", issueId)).FirstOrDefault();
        if (row.Verification is not { } verificationId || row.TestId is not { } testId) return null;
        var prefix = VerificationTestId(verificationId, string.Empty);
        if (!testId.StartsWith(prefix, StringComparison.Ordinal) || testId.Contains(":void:", StringComparison.Ordinal)) return null;
        var key = testId[prefix.Length..];
        if (Shielding.ShieldingVerificationManager.Get(verificationId) is not { } verification) return null;
        if (verification.Barriers.FirstOrDefault(b => b.BarrierKey == key) is not { } barrier) return null;
        var energy = Services.ShieldingVerificationCalculator.EnergyFor(verification, out _);
        return Services.ShieldingShortfall.For(verification, barrier)?.NoticeText(barrier.Label, energy?.Label);
    }

    /// <summary>
    /// How often each test fails (FUP.14): every test follow-up ever opened (open and resolved), counted per modality, make and model
    /// and test, with how many units and sites and the last day one opened; most failures first.
    /// </summary>
    public static List<FailureFrequency> FailureFrequencies() => Db.Query("""
        SELECT COALESCE(u.Modality, ''), COALESCE(u.Make, ''), COALESCE(u.Model, ''), i.TestName, COUNT(*), COUNT(DISTINCT u.ID),
               COUNT(DISTINCT u.SiteID), MAX(i.OpenedDate), SUM(CASE WHEN i.ResolvedDate IS NULL THEN 1 ELSE 0 END)
        FROM TestIssues i
        JOIN TestSessions s ON s.ID = i.SessionID AND i.VerificationID IS NULL
        JOIN Units u ON u.ID = s.UnitID
        WHERE i.SessionID > 0
        GROUP BY u.Modality, u.Make, u.Model, i.TestName
        ORDER BY COUNT(*) DESC, i.TestName
        """, r => new FailureFrequency(r.Str(0) ?? string.Empty, r.Str(1) ?? string.Empty, r.Str(2) ?? string.Empty, r.Str(3) ?? string.Empty,
        r.Int(4) ?? 0, r.Int(5) ?? 0, r.Int(6) ?? 0, r.Date(7), r.Int(8) ?? 0));
}

/// <summary>A test that failed on the same unit before (FUP.05): the latest earlier day, how many earlier failures, and their ids.</summary>
public sealed record RepeatFailure(DateTime LastEarlier, int EarlierCount, IReadOnlyList<int> EarlierIds);

/// <summary>The failed result behind a follow-up: value, unit, limits, decimals, and the test's date and type.</summary>
public sealed record FollowUpResultFacts(double? Value, string? Unit, double? LimitMin, double? LimitMax, int Decimals, DateTime? TestDate, string? TestType)
{
    private string Num(double v) => v.ToString("F" + Math.Clamp(Decimals, 0, 6).ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentCulture);

    private string WithUnit(string text) => string.IsNullOrWhiteSpace(Unit) ? text : $"{text} {Unit}";

    /// <summary>"7.10 mm", or null when nothing was measured.</summary>
    public string? MeasuredText => Value is { } v ? WithUnit(Num(v)) : null;

    /// <summary>"4.00 to 6.00 mm", "at most 6.00 mm", "at least 4.00 mm", or null when there is no limit.</summary>
    public string? LimitText => (LimitMin, LimitMax) switch
    {
        ({ } min, { } max) => WithUnit($"{Num(min)} to {Num(max)}"),
        (null, { } max) => "at most " + WithUnit(Num(max)),
        ({ } min, null) => "at least " + WithUnit(Num(min)),
        _ => null
    };
}

/// <summary>One line of the failure frequency view (FUP.14).</summary>
public sealed record FailureFrequency(string Modality, string Make, string Model, string TestName, int Failures, int Units, int Sites,
    DateTime? LastOpened, int OpenNow)
{
    /// <summary>"GE Revolution", or "Unknown model".</summary>
    public string MakeModel => $"{Make} {Model}".Trim() is { Length: > 0 } text ? text : "Unknown model";
}
