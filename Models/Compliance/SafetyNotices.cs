using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

/// <summary>A manufacturer's recall or safety notice, typed in by hand (Q43): the make, model and software text it names.</summary>
public sealed record SafetyNotice(int Id, string? Reference, string Title, string? Issuer, DateTime? NoticeDate, string Severity, string Make, string? Model, string? SoftwareText,
    string? ActionRequired, string? Details, DateTime? Closed)
{
    public bool IsClosed => Closed is not null;
}

/// <summary>What the rule found about one unit and one notice: whether it matched and, field by field, why.</summary>
public sealed record NoticeMatch(bool Matches, string Reason, bool SoftwareUnknown);

/// <summary>One unit that a notice may concern, with the user's decision and the action to closure.</summary>
public sealed record NoticeUnit(int Id, int NoticeId, int UnitId, string MatchState, string ActionState, DateTime? ActionDate, string? ActionBy, string? ActionNote,
    string UnitLabel, string SiteName, int SiteId, string Reason, bool StillMatches)
{
    public bool IsExcluded => MatchState == SafetyNotices.Excluded;

    public bool IsOpen => !IsExcluded && ActionState is SafetyNotices.ActionOpen or SafetyNotices.InProgress;

    public string StateText => IsExcluded ? "Excluded" : ActionState switch { SafetyNotices.Done => "Done", SafetyNotices.NotNeeded => "Not needed", SafetyNotices.InProgress => "In progress", _ => "Open" };
}

/// <summary>A notice with the counts of its units' actions.</summary>
public sealed record NoticeLine(SafetyNotice Notice, int Units, int Open, int Done)
{
    public bool NeedsAction => !Notice.IsClosed && Open > 0;
}

/// <summary>
/// Manufacturer safety notices (Q43; tables <c>SafetyNotices</c> and <c>SafetyNoticeUnits</c>, synced, staff only). A person types a notice with the make, the model and the
/// software text it names; nothing is fetched from any service. <see cref="Matches"/> finds the units of every site in use whose make (as a brand), model and software
/// text fit, and says what fitted; the person confirms or excludes each unit, and tracks the action of each to closure. A unit whose software is not recorded is listed
/// with that reason, never silently dropped. The decisions (Matched, Confirmed, Excluded; Open, InProgress, Done, NotNeeded) are kept by the sync service when an
/// edit comes from an older version.
/// </summary>
public static class SafetyNotices
{
    public const string MatchedState = "Matched", Confirmed = "Confirmed", Excluded = "Excluded";

    public const string ActionOpen = "Open", InProgress = "InProgress", Done = "Done", NotNeeded = "NotNeeded";

    public const string Entity = "SafetyNotice", UnitEntity = "SafetyNoticeUnit";

    public static readonly IReadOnlyList<string> Severities = ["Information", "Advisory", "Urgent recall"];

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS SafetyNotices (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Reference  TEXT,
                                   Title  TEXT NOT NULL,
                                   Issuer  TEXT,
                                   NoticeDate  TEXT,
                                   Severity  TEXT NOT NULL DEFAULT 'Advisory',
                                   Make  TEXT NOT NULL,
                                   Model  TEXT,
                                   SoftwareText  TEXT,
                                   ActionRequired  TEXT,
                                   Details  TEXT,
                                   CreatedDate  TEXT,
                                   CreatedBy  TEXT,
                                   ClosedDate  TEXT);
                               CREATE TABLE IF NOT EXISTS SafetyNoticeUnits (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   NoticeID  INTEGER NOT NULL,
                                   UnitID  INTEGER NOT NULL,
                                   MatchState  TEXT NOT NULL DEFAULT 'Matched',
                                   ActionState  TEXT NOT NULL DEFAULT 'Open',
                                   ActionDate  TEXT,
                                   ActionBy  TEXT,
                                   ActionNote  TEXT);
                               CREATE UNIQUE INDEX IF NOT EXISTS UX_SafetyNoticeUnits ON SafetyNoticeUnits(NoticeID, UnitID);
                               CREATE INDEX IF NOT EXISTS IX_SafetyNoticeUnits_Unit ON SafetyNoticeUnits(UnitID);
                               """);
    }

    // ---- the matching rule (pure)

    /// <summary>Case, spaces, dashes and underscores do not matter: "Revolution-EX" is "revolution ex".</summary>
    public static string Norm(string? text) =>
        new([.. (text ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit)]);

    /// <summary>
    /// Whether <paramref name="unit"/> fits the notice. The make fits as a brand ("GE HealthCare" is "GE"). An empty model in the notice fits every model; a model ending in
    /// * fits every model that starts with it; else the models must be the same text. Several software texts are separated by ; or ,: the unit's software must contain one
    /// of them (a * at the end is allowed and means the same). An empty software text in the notice fits any software. A unit without recorded software, when the notice
    /// names some, fits with <see cref="NoticeMatch.SoftwareUnknown"/> true, so the person can check it.
    /// </summary>
    public static NoticeMatch Matches(SafetyNotice notice, string? make, string? model, string? software)
    {
        if (!MakeNames.SameBrand(notice.Make, make) && Norm(notice.Make) != Norm(make))
            return new NoticeMatch(false, $"Make {Show(make)} is not {notice.Make}", false);
        var reasons = new List<string> { $"Make {notice.Make}" };
        if (!string.IsNullOrWhiteSpace(notice.Model))
        {
            var wanted = notice.Model.Trim();
            var prefix = wanted.EndsWith('*');
            var n = Norm(prefix ? wanted[..^1] : wanted);
            var have = Norm(model);
            if (prefix ? !have.StartsWith(n, StringComparison.Ordinal) : have != n)
                return new NoticeMatch(false, $"Model {Show(model)} is not {wanted}", false);
            reasons.Add($"model {model!.Trim()}");
        }

        var options = Options(notice.SoftwareText);
        if (options.Count == 0) return new NoticeMatch(true, string.Join(", ", reasons) + "; the notice names no software", false);
        if (string.IsNullOrWhiteSpace(software))
            return new NoticeMatch(true, string.Join(", ", reasons) + $"; software not recorded on the unit (notice: {notice.SoftwareText!.Trim()})", true);
        var haveSoftware = Norm(software);
        var hit = options.FirstOrDefault(o => haveSoftware.Contains(Norm(o.TrimEnd('*')), StringComparison.Ordinal));
        return hit is null
            ? new NoticeMatch(false, $"Software {software.Trim()} is not {notice.SoftwareText!.Trim()}", false)
            : new NoticeMatch(true, string.Join(", ", reasons) + $", software {software.Trim()} fits {hit.Trim()}", false);
    }

    private static List<string> Options(string? text) =>
        (text ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(o => Norm(o).Length > 0).ToList();

    private static string Show(string? text) => string.IsNullOrWhiteSpace(text) ? "(none)" : text.Trim();

    public static string? Problem(string? title, string? make, string? severity, DateTime? date) =>
        string.IsNullOrWhiteSpace(title) ? "Enter the title of the notice."
        : string.IsNullOrWhiteSpace(make) ? "Enter the make the notice names."
        : !Severities.Contains(severity ?? "") ? "Choose the severity."
        : date is { } d && d.Date > DateTime.Today.AddDays(1) ? "A notice can't be dated in the future." : null;

    // ---- reading

    private const string NoticeColumns = "ID, Reference, Title, Issuer, NoticeDate, Severity, Make, Model, SoftwareText, ActionRequired, Details, ClosedDate";

    private static SafetyNotice ReadNotice(SqliteDataReader r) =>
        new(r.Int(0) ?? 0, r.Str(1), r.Str(2) ?? "", r.Str(3), r.Date(4), r.Str(5) ?? "Advisory", r.Str(6) ?? "", r.Str(7), r.Str(8), r.Str(9), r.Str(10), r.Date(11));

    public static SafetyNotice? Find(int id) =>
        Db.QueryFirst($"SELECT {NoticeColumns} FROM SafetyNotices WHERE ID = $id", ReadNotice, ("$id", id));

    /// <summary>Every notice (open ones first, newest first) with its counts. Units of archived sites and merged duplicates are not counted.</summary>
    public static List<NoticeLine> Lines()
    {
        ClientAccess.EnsureCanEdit();
        var notices = Db.Query($"SELECT {NoticeColumns} FROM SafetyNotices", ReadNotice);
        var counts = Db.Query($"""
                               SELECT nu.NoticeID, nu.MatchState, nu.ActionState FROM SafetyNoticeUnits nu JOIN Units u ON u.ID = nu.UnitID WHERE {LiveRecords.Unit("u")}
                               """, r => (Notice: r.Int(0) ?? 0, Match: r.Str(1), Action: r.Str(2))).ToLookup(x => x.Notice);
        return notices.Select(n =>
            {
                var live = counts[n.Id].Where(c => c.Match != Excluded).ToList();
                return new NoticeLine(n, live.Count, live.Count(c => c.Action is ActionOpen or InProgress), live.Count(c => c.Action is Done or NotNeeded));
            })
            .OrderBy(l => l.Notice.IsClosed).ThenByDescending(l => l.Notice.NoticeDate ?? DateTime.MinValue).ThenByDescending(l => l.Notice.Id).ToList();
    }

    /// <summary>The units of a notice on every site, matched or added by hand, with their decision and action, and what the rule says now.</summary>
    public static List<NoticeUnit> UnitsOf(int noticeId)
    {
        ClientAccess.EnsureCanEdit();
        if (Find(noticeId) is not { } notice) return [];
        return Db.Query($"""
                         SELECT nu.ID, nu.NoticeID, nu.UnitID, nu.MatchState, nu.ActionState, nu.ActionDate, nu.ActionBy, nu.ActionNote,
                                u.Make, u.Model, u.SoftwareVersion, u.Room, u.SerialNumber, u.Modality, s.ID, s.FacilityName, s.SiteName
                         FROM SafetyNoticeUnits nu JOIN Units u ON u.ID = nu.UnitID LEFT JOIN Sites s ON s.ID = u.SiteID
                         WHERE nu.NoticeID = $n AND {LiveRecords.Unit("u")}
                         ORDER BY s.SiteName, u.Modality, u.SerialNumber
                         """,
            r =>
            {
                var match = Matches(notice, r.Str(8), r.Str(9), r.Str(10));
                var label = string.Join(" ", new[] { r.Str(13), r.Str(8), r.Str(9) }.Where(t => !string.IsNullOrWhiteSpace(t))) + (r.Str(12) is { Length: > 0 } sn ? $" ({sn})" : "");
                return new NoticeUnit(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2) ?? 0, r.Str(3) ?? MatchedState, r.Str(4) ?? ActionOpen, r.Date(5), r.Str(6), r.Str(7),
                    label, r.Str(16) ?? r.Str(15) ?? "", r.Int(14) ?? 0, match.Reason, match.Matches);
            }, ("$n", noticeId));
    }

    // ---- writing

    public static int Save(int id, string? reference, string? title, string? issuer, DateTime? noticeDate, string severity, string? make, string? model, string? software,
        string? actionRequired, string? details)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(title, make, severity, noticeDate) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var parameters = new (string, object?)[]
        {
            ("$r", reference.NullIfBlank()), ("$t", title!.Trim()), ("$i", issuer.NullIfBlank()), ("$d", noticeDate?.ToIsoDay()), ("$sev", severity), ("$mk", make!.Trim()),
            ("$mo", model.NullIfBlank()), ("$sw", software.NullIfBlank()), ("$a", actionRequired.NullIfBlank()), ("$det", details.NullIfBlank())
        };
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, """
                                              INSERT INTO SafetyNotices (Reference, Title, Issuer, NoticeDate, Severity, Make, Model, SoftwareText, ActionRequired, Details, CreatedDate, CreatedBy)
                                              VALUES ($r, $t, $i, $d, $sev, $mk, $mo, $sw, $a, $det, $now, $by)
                                              """, [.. parameters, ("$now", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)), ("$by", AuditTrail.CurrentUserName)]);
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Notice", null, title.Trim());
        }
        else
        {
            Db.Execute(transaction, """
                                    UPDATE SafetyNotices SET Reference = $r, Title = $t, Issuer = $i, NoticeDate = $d, Severity = $sev, Make = $mk, Model = $mo, SoftwareText = $sw,
                                        ActionRequired = $a, Details = $det WHERE ID = $id
                                    """, [.. parameters, ("$id", id)]);
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Changed, "Notice", null, title.Trim());
        }

        transaction.Commit();
        return id;
    }

    /// <summary>
    /// Finds the units that fit a notice and adds each that is not listed yet (state Matched, action Open). A unit already listed keeps the person's decision and the
    /// action; an excluded unit is never added again. Returns how many units were added.
    /// </summary>
    public static int Refresh(int noticeId)
    {
        ClientAccess.EnsureCanEdit();
        if (Find(noticeId) is not { } notice) return 0;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var units = Db.Query(transaction, $"SELECT u.ID, u.Make, u.Model, u.SoftwareVersion FROM Units u WHERE {LiveRecords.Unit("u")} AND IFNULL(u.ServiceStatus, '') <> 'Retired'",
            r => (Id: r.Int(0) ?? 0, Make: r.Str(1), Model: r.Str(2), Software: r.Str(3)));
        var listed = Db.Query(transaction, "SELECT UnitID FROM SafetyNoticeUnits WHERE NoticeID = $n", r => r.Int(0) ?? 0, ("$n", noticeId)).ToHashSet();
        var added = 0;
        foreach (var unit in units.Where(u => !listed.Contains(u.Id) && Matches(notice, u.Make, u.Model, u.Software).Matches))
        {
            Db.Insert(transaction, "INSERT INTO SafetyNoticeUnits (NoticeID, UnitID, MatchState, ActionState) VALUES ($n, $u, 'Matched', 'Open')", ("$n", noticeId), ("$u", unit.Id));
            added++;
        }

        if (added > 0) AuditTrail.Record(transaction, Entity, Key(noticeId), AuditTrail.Changed, "Units", null, $"{added} unit{(added == 1 ? "" : "s")} matched");
        transaction.Commit();
        return added;
    }

    /// <summary>Refreshes every open notice (after a unit's make, model or software changed, or on a schedule the user starts).</summary>
    public static int RefreshOpen() => Lines().Where(l => !l.Notice.IsClosed).Sum(l => Refresh(l.Notice.Id));

    /// <summary>The person confirms (<see cref="Confirmed"/>), excludes (<see cref="Excluded"/>, which also closes its action as not needed) or puts a unit back to Matched. Only the match columns change.</summary>
    public static void Decide(int noticeUnitId, string matchState)
    {
        ClientAccess.EnsureCanEdit();
        if (matchState is not (MatchedState or Confirmed or Excluded)) throw new ArgumentException("Choose Matched, Confirmed or Excluded.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var row = ReadRow(transaction, noticeUnitId) ?? throw new InvalidOperationException("That unit is no longer on the notice.");
        if (row.Match == matchState) return;
        if (matchState == Excluded)
            Db.Execute(transaction, "UPDATE SafetyNoticeUnits SET MatchState = $m, ActionState = $a, ActionDate = $d, ActionBy = $by WHERE ID = $id",
                ("$m", matchState), ("$a", NotNeeded), ("$d", DateTime.Today.ToIsoDay()), ("$by", AuditTrail.CurrentUserName), ("$id", noticeUnitId));
        else
            Db.Execute(transaction, "UPDATE SafetyNoticeUnits SET MatchState = $m" + (row.Action == NotNeeded ? ", ActionState = 'Open', ActionDate = NULL, ActionBy = NULL" : "") + " WHERE ID = $id",
                ("$m", matchState), ("$id", noticeUnitId));
        AuditTrail.Record(transaction, UnitEntity, Key(noticeUnitId), AuditTrail.Changed, "Match", row.Match, matchState);
        transaction.Commit();
    }

    /// <summary>Adds a unit the rule did not find (a person knows better), as Confirmed.</summary>
    public static int AddUnit(int noticeId, int unitId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.QueryFirst(transaction, "SELECT ID FROM SafetyNoticeUnits WHERE NoticeID = $n AND UnitID = $u", r => r.Int(0), ("$n", noticeId), ("$u", unitId));
        if (existing is { } id)
        {
            transaction.Rollback();
            Decide(id, Confirmed);
            return id;
        }

        var added = (int)Db.Insert(transaction, "INSERT INTO SafetyNoticeUnits (NoticeID, UnitID, MatchState, ActionState) VALUES ($n, $u, 'Confirmed', 'Open')", ("$n", noticeId), ("$u", unitId));
        AuditTrail.Record(transaction, UnitEntity, Key(added), AuditTrail.Created, "Match", null, Confirmed);
        transaction.Commit();
        return added;
    }

    /// <summary>Sets the action of one unit (Open, InProgress, Done, NotNeeded) with a note. The day and the account are written for Done and NotNeeded.</summary>
    public static void SetAction(int noticeUnitId, string actionState, string? note)
    {
        ClientAccess.EnsureCanEdit();
        if (actionState is not (ActionOpen or InProgress or Done or NotNeeded)) throw new ArgumentException("Choose Open, In progress, Done or Not needed.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var row = ReadRow(transaction, noticeUnitId) ?? throw new InvalidOperationException("That unit is no longer on the notice.");
        var closing = actionState is Done or NotNeeded;
        if (row.Match == Excluded && actionState != NotNeeded) throw new InvalidOperationException("An excluded unit has no action. Put it back first.");
        Db.Execute(transaction, "UPDATE SafetyNoticeUnits SET ActionState = $a, ActionDate = $d, ActionBy = $by, ActionNote = $n WHERE ID = $id",
            ("$a", actionState), ("$d", closing ? DateTime.Today.ToIsoDay() : null), ("$by", closing ? AuditTrail.CurrentUserName : null), ("$n", note.NullIfBlank()), ("$id", noticeUnitId));
        AuditTrail.Record(transaction, UnitEntity, Key(noticeUnitId), AuditTrail.Changed, "Action", row.Action, actionState);
        transaction.Commit();
    }

    /// <summary>Closes a notice (every action must be Done or Not needed) or opens it again.</summary>
    public static void SetClosed(int noticeId, bool closed)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (closed && Db.ScalarLong(transaction, $"""
                                                  SELECT COUNT(*) FROM SafetyNoticeUnits nu JOIN Units u ON u.ID = nu.UnitID
                                                  WHERE nu.NoticeID = $n AND nu.MatchState <> 'Excluded' AND nu.ActionState IN ('Open', 'InProgress') AND {LiveRecords.Unit("u")}
                                                  """, ("$n", noticeId)) > 0)
            throw new InvalidOperationException("Some units still have an open action. Close each one first.");
        Db.Execute(transaction, "UPDATE SafetyNotices SET ClosedDate = $d WHERE ID = $id", ("$d", closed ? DateTime.Today.ToIsoDay() : null), ("$id", noticeId));
        AuditTrail.Record(transaction, Entity, Key(noticeId), AuditTrail.Changed, "Closed", null, closed ? "Closed" : "Reopened");
        transaction.Commit();
    }

    public static void Delete(int noticeId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var notice = Db.QueryFirst(transaction, $"SELECT {NoticeColumns} FROM SafetyNotices WHERE ID = $id", ReadNotice, ("$id", noticeId));
        if (notice is null) return;
        Db.Execute(transaction, "DELETE FROM SafetyNoticeUnits WHERE NoticeID = $id", ("$id", noticeId));
        Db.Execute(transaction, "DELETE FROM SafetyNotices WHERE ID = $id", ("$id", noticeId));
        AuditTrail.Record(transaction, Entity, Key(noticeId), AuditTrail.Deleted, "Notice", notice.Title, null);
        transaction.Commit();
    }

    /// <summary>Open actions over units in use across all notices that are not closed (for Needs attention), with the number of notices.</summary>
    public static (int Notices, int Units) OpenCounts()
    {
        var lines = Lines().Where(l => l.NeedsAction).ToList();
        return (lines.Count, lines.Sum(l => l.Open));
    }

    private static (string Match, string Action)? ReadRow(SqliteTransaction transaction, int id) =>
        Db.QueryFirst(transaction, "SELECT MatchState, ActionState FROM SafetyNoticeUnits WHERE ID = $id", r => ((string Match, string Action)?)(r.Str(0) ?? MatchedState, r.Str(1) ?? ActionOpen), ("$id", id));

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
