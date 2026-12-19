using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.RadiationSafety;

/// <summary>
/// A reporting rule an incident can fall under (B3.18): who to tell and by when, counted from discovery. <see cref="NoticeHours"/> is the first
/// notice (0: at once; null: none), <see cref="WrittenDays"/> the written report (calendar days, or business days when <see cref="BusinessDays"/>),
/// counted from discovery or, when <see cref="WrittenFromNotice"/>, from the first notice (its recorded day, else its due time).
/// </summary>
public sealed record ReportingRule(string Key, string Label, string Citation, double? NoticeHours, bool NoticeByNextDay, int? WrittenDays, bool BusinessDays, string Note,
    bool WrittenFromNotice = false)
{
    public bool HasClock => NoticeHours is not null || NoticeByNextDay || WrittenDays is not null;
}

/// <summary>One step of an incident's checklist.</summary>
public sealed record IncidentStep(string Key, string Text);

/// <summary>A deadline of an incident: what is due and when.</summary>
public sealed record IncidentDeadline(string What, DateTime Due, bool Done);

/// <summary>A radiation incident or near miss at a client site (B3.18). No patient name or record number: the facts say what happened, not to whom.</summary>
public sealed record RadiationIncident(int Id, int SiteId, int? UnitId, string Reference, string Kind, DateTime EventDate, DateTime DiscoveredAt, string Summary,
    string? Facts, string? PeopleTold, string? DoseEstimate, int? DoseReportId, string RuleKey, string? CustomCitation, double? CustomNoticeHours, int? CustomReportDays,
    DateTime? NotifiedDate, DateTime? ReportSentDate, IReadOnlySet<string> StepsDone, string? RootCause, string? Actions, DateTime? ClosedDate, string? ClosedBy,
    string? CreatedBy)
{
    public bool IsClosed => ClosedDate is not null;

    public ReportingRule Rule => RadiationIncidents.RuleFor(this);
}

/// <summary>
/// The radiation incident log (B3.18; table <c>RadiationIncidents</c>, synced, staff only): incidents and near misses per site with the facts, a
/// dose estimate (and the dose report it came from), the reporting clock of the rule it falls under, a checklist of steps, a letter draft and the
/// RSO's close. An open incident's deadlines join the Regulatory clock on the Dashboard.
/// <para>
/// Built-in rules (federal; in an Agreement State the state's compatible rule applies, often with the same clock; the site's state agency comes from
/// Resources › Regulations):
/// 10 CFR 35.3045 medical event: notify the NRC Operations Center no later than the next calendar day after discovery, written report within 15 days;
/// 10 CFR 35.3047 dose to an embryo/fetus or nursing child: the same clock;
/// 10 CFR 20.2201(a)(1)(i) lost or stolen licensed material, 1,000 × the Appendix C quantity: telephone immediately; (a)(1)(ii) over 10 × and still
/// missing: telephone within 30 days; 20.2201(b) written report within 30 days after the telephone report;
/// 10 CFR 20.2202(a) immediate notification and 20.2202(b) 24-hour notification (overexposures and releases at the thresholds there); 20.2203(a)(1)
/// written report within 30 days after learning of the event;
/// 10 CFR 30.50(a) 4-hour report (an event that prevents protective actions) and 30.50(b) 24-hour report (unplanned contamination, equipment failure and the
/// like); 30.50(c)(2) written follow-up within 30 days of the initial report;
/// The Joint Commission sentinel event (for example prolonged fluoroscopy with a cumulative skin dose over 15 Gy): a comprehensive systematic analysis and
/// action plan within 45 business days. State x-ray rules differ: "State or other rule" takes the citation and clock from the state's regulation.
/// </para>
/// </summary>
public static class RadiationIncidents
{
    public const string Table = "RadiationIncidents", Entity = "RadiationIncident";

    public const string NoRuleKey = "none", CustomKey = "custom";

    public static readonly IReadOnlyList<string> Kinds =
        ["Wrong patient or exam", "Repeat or unnecessary exposure", "High skin dose", "Pregnant patient exposed", "Medical event (therapy or NM dose)", "Lost or stolen source",
         "Contamination or spill", "Staff overexposure", "Equipment fault", "Near miss", "Other"];

    public static readonly IReadOnlyList<ReportingRule> Rules =
    [
        new(NoRuleKey, "Not reportable (internal record)", "", null, false, null, false, "No regulator's clock. Keep the record and its actions."),
        new("nrc-35.3045", "NRC medical event", "10 CFR 35.3045", null, true, 15, false,
            "Notify the NRC Operations Center no later than the next calendar day after discovery; written report within 15 days. Tell the referring physician and the patient within 24 hours."),
        new("nrc-35.3047", "NRC dose to an embryo/fetus or nursing child", "10 CFR 35.3047", null, true, 15, false,
            "Notify the NRC Operations Center no later than the next calendar day after discovery; written report within 15 days."),
        // 10 CFR 20.2201(a)(1)(i): telephone immediately after the loss becomes known; 20.2201(b)(1): written report within 30 days after the telephone report.
        new("nrc-20.2201-a1i", "NRC lost or stolen material, 1,000 × Appendix C (immediate)", "10 CFR 20.2201(a)(1)(i), (b)", 0, false, 30, false,
            "Telephone the NRC Operations Center immediately; written report within 30 days after the telephone report.", WrittenFromNotice: true),
        // 10 CFR 20.2201(a)(1)(ii): over 10 × Appendix C and still missing: telephone within 30 days after the loss becomes known; 20.2201(b)(1) as above.
        new("nrc-20.2201-a1ii", "NRC lost or stolen material, 10 × Appendix C (30 days)", "10 CFR 20.2201(a)(1)(ii), (b)", 30 * 24, false, 30, false,
            "Telephone within 30 days if it is still missing; written report within 30 days after the telephone report.", WrittenFromNotice: true),
        // 10 CFR 20.2202(a): immediate notification; 20.2203(a)(1): written report within 30 days after learning of the event.
        new("nrc-20.2202-a", "NRC overexposure or release (immediate)", "10 CFR 20.2202(a), 20.2203(a)", 0, false, 30, false,
            "Notify the NRC Operations Center immediately; written report within 30 days after learning of it."),
        // 10 CFR 20.2202(b): notification within 24 hours of discovery; 20.2203(a)(1): written report within 30 days.
        new("nrc-20.2202-b", "NRC overexposure or release (24-hour report)", "10 CFR 20.2202(b), 20.2203(a)", 24, false, 30, false,
            "Notify within 24 hours of discovery; written report within 30 days after learning of it."),
        // 10 CFR 30.50(a): report within 4 hours of discovery; 30.50(c)(2): written follow-up within 30 days of the initial report.
        new("nrc-30.50-a", "NRC event report, 4 hours (protective actions prevented)", "10 CFR 30.50(a), (c)(2)", 4, false, 30, false,
            "Notify the NRC Operations Center within 4 hours of discovery; written follow-up within 30 days of that report.", WrittenFromNotice: true),
        // 10 CFR 30.50(b): report within 24 hours of discovery (for example unplanned contamination needing restricted access over 24 hours); 30.50(c)(2) as above.
        new("nrc-30.50-b", "NRC event report, 24 hours (contamination, equipment failure)", "10 CFR 30.50(b), (c)(2)", 24, false, 30, false,
            "Notify the NRC Operations Center within 24 hours of discovery; written follow-up within 30 days of that report.", WrittenFromNotice: true),
        new("tjc-sentinel", "The Joint Commission sentinel event", "TJC Sentinel Event Policy", null, false, 45, true,
            "Comprehensive systematic analysis and action plan within 45 business days of becoming aware (for example fluoroscopy with a cumulative skin dose over 15 Gy)."),
        new(CustomKey, "State or other rule", "", null, false, null, false, "Type the citation and the clock of the state's rule (Resources › Regulations has the state's pages).")
    ];

    public static readonly IReadOnlyList<IncidentStep> Steps =
    [
        new("facts", "Event facts and who was told"),
        new("dose", "Dose estimate"),
        new("cause", "Root cause"),
        new("actions", "Corrective actions"),
        new("report", "Report or letter sent"),
        new("rso", "RSO review")
    ];

    public static ReportingRule RuleFor(RadiationIncident incident)
    {
        var rule = Rules.FirstOrDefault(r => r.Key == incident.RuleKey) ?? Rules[0];
        return rule.Key != CustomKey ? rule
            : rule with { Citation = incident.CustomCitation ?? "", NoticeHours = incident.CustomNoticeHours, WrittenDays = incident.CustomReportDays };
    }

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS RadiationIncidents (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   UnitID  INTEGER,
                                   Reference  TEXT NOT NULL,
                                   Kind  TEXT NOT NULL,
                                   EventDate  TEXT NOT NULL,
                                   DiscoveredAt  TEXT NOT NULL,
                                   Summary  TEXT NOT NULL,
                                   Facts  TEXT,
                                   PeopleTold  TEXT,
                                   DoseEstimate  TEXT,
                                   DoseReportID  INTEGER,
                                   RuleKey  TEXT NOT NULL DEFAULT 'none',
                                   CustomCitation  TEXT,
                                   CustomNoticeHours  REAL,
                                   CustomReportDays  INTEGER,
                                   NotifiedDate  TEXT,
                                   ReportSentDate  TEXT,
                                   StepsDone  TEXT,
                                   RootCause  TEXT,
                                   Actions  TEXT,
                                   ClosedDate  TEXT,
                                   ClosedBy  TEXT,
                                   CreatedBy  TEXT,
                                   CreatedDate  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_RadiationIncidents_Site ON RadiationIncidents(SiteID, EventDate);
                               """);
    }

    private const string Columns = "ID, SiteID, UnitID, Reference, Kind, EventDate, DiscoveredAt, Summary, Facts, PeopleTold, DoseEstimate, DoseReportID, RuleKey, CustomCitation, " +
                                   "CustomNoticeHours, CustomReportDays, NotifiedDate, ReportSentDate, StepsDone, RootCause, Actions, ClosedDate, ClosedBy, CreatedBy";

    private static RadiationIncident Read(SqliteDataReader r) => new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Int(2), r.Str(3) ?? "", r.Str(4) ?? "Other", r.Date(5) ?? DateTime.MinValue,
        ParseMoment(r.Str(6)) ?? r.Date(5) ?? DateTime.MinValue, r.Str(7) ?? "", r.Str(8), r.Str(9), r.Str(10), r.Int(11), r.Str(12) ?? NoRuleKey, r.Str(13), r.Real(14), r.Int(15),
        r.Date(16), r.Date(17), (r.Str(18) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(),
        r.Str(19), r.Str(20), r.Date(21), r.Str(22), r.Str(23));

    /// <summary>
    /// Discovery is kept with its hour and UTC offset ("2026-12-12T09:40-05:00") so an installation in another time zone reads the same moment; read back
    /// as this computer's local time. Older rows without an offset are read as local time.
    /// </summary>
    public static DateTime? ParseMoment(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var at) ? at : null;

    public static string Moment(DateTime at) =>
        new DateTimeOffset(DateTime.SpecifyKind(at, at.Kind == DateTimeKind.Utc ? DateTimeKind.Utc : DateTimeKind.Local)).ToString("yyyy-MM-ddTHH:mmzzz", CultureInfo.InvariantCulture);

    public static List<RadiationIncident> ForSites(IReadOnlySet<int>? sites)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query($"SELECT {Columns} FROM RadiationIncidents ORDER BY (ClosedDate IS NOT NULL), EventDate DESC, ID DESC", Read)
            .Where(i => sites is null || sites.Contains(i.SiteId)).ToList();
    }

    public static RadiationIncident? Get(int id) => Db.QueryFirst($"SELECT {Columns} FROM RadiationIncidents WHERE ID = $id", Read, ("$id", id));

    /// <summary>The incident's deadlines from its rule (pure): the first notice and the written report, each done when its date is set.</summary>
    public static IReadOnlyList<IncidentDeadline> Deadlines(RadiationIncident incident)
    {
        var rule = incident.Rule;
        var list = new List<IncidentDeadline>();
        var who = rule.Citation.Length > 0 ? $" ({rule.Citation})" : "";
        if (rule.NoticeByNextDay)
            list.Add(new IncidentDeadline("First notice" + who, incident.DiscoveredAt.Date.AddDays(2).AddMinutes(-1), incident.NotifiedDate is not null));
        else if (rule.NoticeHours is { } hours)
            list.Add(new IncidentDeadline(hours == 0 ? "First notice, at once" + who : "First notice" + who, incident.DiscoveredAt.AddHours(hours), incident.NotifiedDate is not null));
        if (rule.WrittenDays is { } days)
        {
            // From the first notice where the rule says so (20.2201(b), 30.50(c)(2)): its recorded day, else the day it is due.
            var from = rule.WrittenFromNotice ? (incident.NotifiedDate ?? list.FirstOrDefault()?.Due ?? incident.DiscoveredAt).Date : incident.DiscoveredAt.Date;
            list.Add(new IncidentDeadline(rule.BusinessDays ? "Analysis and action plan" + who : "Written report" + who,
                rule.BusinessDays ? AddBusinessDays(from, days) : from.AddDays(days), incident.ReportSentDate is not null));
        }
        return list;
    }

    /// <summary>The day <paramref name="days"/> working days (Monday to Friday) after <paramref name="from"/> (pure; holidays are not known here).</summary>
    public static DateTime AddBusinessDays(DateTime from, int days)
    {
        var day = from.Date;
        while (days > 0)
        {
            day = day.AddDays(1);
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) days--;
        }

        return day;
    }

    /// <summary>The next open deadline, or null.</summary>
    public static IncidentDeadline? NextDue(RadiationIncident incident) =>
        incident.IsClosed ? null : Deadlines(incident).Where(d => !d.Done).OrderBy(d => d.Due).FirstOrDefault();

    /// <summary>"2 d 6 h", "5 h", "3 d late" (pure).</summary>
    public static string Countdown(DateTime due, DateTime now)
    {
        var left = due - now;
        if (left < TimeSpan.Zero)
        {
            var late = -left;
            return late.TotalDays >= 1 ? $"{(int)late.TotalDays} d late" : $"{Math.Max(1, (int)late.TotalHours)} h late";
        }

        return left.TotalDays >= 1 ? $"{(int)left.TotalDays} d {left.Hours} h" : $"{Math.Max(0, (int)left.TotalHours)} h {left.Minutes} min";
    }

    /// <summary>
    /// The next reference for a year with this installation's short suffix: INC-2026-001-3FA2, INC-2026-002-3FA2… Two installations that add an incident
    /// offline before they sync count the same numbers; the suffix keeps their references apart.
    /// </summary>
    public static string NextReference(int year)
    {
        var prefix = $"INC-{year}-";
        var used = Db.Query("SELECT Reference FROM RadiationIncidents WHERE Reference LIKE $p", r => r.Str(0), ("$p", prefix + "%"))
            .Select(r => r is null ? 0 : int.TryParse(new string(r[prefix.Length..].TakeWhile(char.IsDigit).ToArray()), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .DefaultIfEmpty(0).Max();
        return $"{prefix}{(used + 1).ToString("000", CultureInfo.InvariantCulture)}-{InstallationSuffix}";
    }

    /// <summary>Four letters or digits of this installation's id (a random four for a run without one, as in tests).</summary>
    private static string InstallationSuffix
    {
        get
        {
            var id = Services.DatabaseEncryption.Device?.InstallationId ?? "";
            var letters = new string(id.Where(char.IsLetterOrDigit).ToArray());
            if (letters.Length < 4) letters = Guid.NewGuid().ToString("N");
            return letters[..4].ToUpperInvariant();
        }
    }

    public static string? Problem(string? summary, string? kind, DateTime? eventDate, DateTime? discovered, string ruleKey, double? noticeHours, int? reportDays)
    {
        if (string.IsNullOrWhiteSpace(summary)) return "Say in a few words what happened (no patient name).";
        if (!Kinds.Contains(kind)) return "Choose the kind of event.";
        if (eventDate is null) return "Enter the day of the event.";
        if (discovered is null) return "Enter when it was discovered: the reporting clock starts then.";
        if (discovered.Value.Date < eventDate.Value.Date) return "It can't be discovered before it happened.";
        if (eventDate.Value.Date > DateTime.Today || discovered.Value.Date > DateTime.Today) return "An event can't be dated in the future.";
        if (Rules.All(r => r.Key != ruleKey)) return "Choose the reporting rule.";
        if (ruleKey == CustomKey && noticeHours is null && reportDays is null) return "Type the state rule's clock: hours to the first notice, days to the written report, or both.";
        if (noticeHours is < 0 || reportDays is < 0) return "The clock can't be negative.";
        return null;
    }

    /// <summary>Saves an incident's facts (a new one gets its reference); the steps, dates and close are kept.</summary>
    public static int Save(int id, int siteId, int? unitId, string kind, DateTime? eventDate, DateTime? discovered, string summary, string? facts, string? told,
        string? dose, int? doseReportId, string ruleKey, string? citation, double? noticeHours, int? reportDays, string? rootCause, string? actions)
    {
        if (Problem(summary, kind, eventDate, discovered, ruleKey, noticeHours, reportDays) is { } problem) throw new ArgumentException(problem);
        if (id != 0) EnsureOpen(id);
        var custom = ruleKey == CustomKey;
        var values = new List<(string, object?)>
        {
            ("SiteID", siteId), ("UnitID", unitId), ("Kind", kind), ("EventDate", eventDate!.Value.ToIsoDay()), ("DiscoveredAt", Moment(discovered!.Value)),
            ("Summary", summary.Trim()), ("Facts", facts.NullIfBlank()), ("PeopleTold", told.NullIfBlank()), ("DoseEstimate", dose.NullIfBlank()), ("DoseReportID", doseReportId),
            ("RuleKey", ruleKey), ("CustomCitation", custom ? citation.NullIfBlank() : null), ("CustomNoticeHours", custom ? noticeHours : null),
            ("CustomReportDays", custom ? reportDays : null), ("RootCause", rootCause.NullIfBlank()), ("Actions", actions.NullIfBlank())
        };
        if (id == 0)
        {
            ClientAccess.EnsureCanEdit();
            values.Add(("Reference", NextReference(eventDate.Value.Year)));
            values.Add(("CreatedBy", GlobalConfig.currentUser?.DisplayName));
            values.Add(("CreatedDate", DateTime.Now.ToString("s", CultureInfo.InvariantCulture)));
        }

        return SafetyStore.Save(Table, Entity, id, values, summary.Trim());
    }

    /// <summary>Ticks or clears a step of the checklist.</summary>
    public static void SetStep(int id, string step, bool done)
    {
        if (Steps.All(s => s.Key != step)) throw new ArgumentException("Unknown step.");
        var incident = Get(id) ?? throw new InvalidOperationException("That incident no longer exists.");
        if (incident.IsClosed) throw new InvalidOperationException("A closed incident's steps stay as they are. Reopen it first.");
        var steps = incident.StepsDone.ToHashSet();
        if (done) steps.Add(step);
        else steps.Remove(step);
        SafetyStore.Set(Table, Entity, id, "StepsDone", string.Join(",", Steps.Select(s => s.Key).Where(steps.Contains)), "Steps",
            $"{Steps.First(s => s.Key == step).Text}: {(done ? "done" : "not done")}");
    }

    /// <summary>Records the day the first notice went (null clears it).</summary>
    public static void MarkNotified(int id, DateTime? day)
    {
        EnsureOpen(id);
        SafetyStore.Set(Table, Entity, id, "NotifiedDate", day?.ToIsoDay(), "First notice");
    }

    /// <summary>Records the day the written report went (null clears it).</summary>
    public static void MarkReportSent(int id, DateTime? day)
    {
        EnsureOpen(id);
        SafetyStore.Set(Table, Entity, id, "ReportSentDate", day?.ToIsoDay(), "Written report");
    }

    /// <summary>A closed incident is the RSO's signed record (locked in sync too): nothing changes until an administrator reopens it.</summary>
    private static RadiationIncident EnsureOpen(int id)
    {
        var incident = Get(id) ?? throw new InvalidOperationException("That incident no longer exists.");
        if (incident.IsClosed) throw new InvalidOperationException("This incident is closed. An administrator reopens it first.");
        return incident;
    }

    /// <summary>
    /// The RSO closes the incident: every step done and every deadline met first. <paramref name="rso"/> is the RSO's name as signed on paper.
    /// </summary>
    public static void Close(int id, DateTime day, string? rso)
    {
        var incident = EnsureOpen(id);
        if (Steps.FirstOrDefault(s => s.Key != "rso" && !incident.StepsDone.Contains(s.Key)) is { } open) throw new InvalidOperationException($"Finish the step \"{open.Text}\" first.");
        if (Deadlines(incident).FirstOrDefault(d => !d.Done) is { } due) throw new InvalidOperationException($"Record the {due.What.ToLowerInvariant()} first.");
        if (string.IsNullOrWhiteSpace(rso)) throw new ArgumentException("Name the RSO who reviewed and closes it.");
        ClientAccess.EnsureCanEdit();
        SafetyStore.Save(Table, Entity, id, [("ClosedDate", day.ToIsoDay()), ("ClosedBy", rso.Trim()), ("StepsDone", string.Join(",", Steps.Select(s => s.Key)))], $"Closed by {rso.Trim()}");
    }

    /// <summary>An administrator reopens a closed incident (the one change sync lets through on a closed row: ClosedDate and ClosedBy cleared).</summary>
    public static void Reopen(int id)
    {
        ClientAccess.EnsureAdministrator("Only an administrator reopens a closed incident.");
        if (Get(id) is not { IsClosed: true }) throw new InvalidOperationException("That incident isn't closed.");
        SafetyStore.Save(Table, Entity, id, [("ClosedDate", null), ("ClosedBy", null)], "Reopened");
    }

    /// <summary>An administrator deletes an open incident record; a closed one is kept (sync refuses its delete too).</summary>
    public static void Delete(int id)
    {
        ClientAccess.EnsureAdministrator("Only an administrator deletes an incident record. It is evidence.");
        if (Get(id) is { IsClosed: true }) throw new InvalidOperationException("A closed incident is kept as evidence. An administrator reopens it before it can be deleted.");
        SafetyStore.Delete(Table, Entity, id, "Only an administrator deletes an incident record. It is evidence.");
    }

    /// <summary>The open incidents' deadlines for the Regulatory clock (staff only; archived sites drop out).</summary>
    public static List<Dashboard.RegulatoryDeadline> ClockDeadlines(DateTime today, IReadOnlySet<int>? sites = null)
    {
        if (GlobalConfig.currentUser is not { } viewer || !(viewer.IsAdministrator || viewer.AccessLevel == AccessLevels.Physicist)) return [];
        var names = Db.Query($"SELECT ID, IFNULL(SiteName, FacilityName) FROM Sites s WHERE {LiveRecords.Site("s")}", r => (Id: r.Int(0) ?? 0, Name: r.Str(1) ?? ""))
            .ToDictionary(s => s.Id, s => s.Name);
        return Db.Query($"SELECT {Columns} FROM RadiationIncidents WHERE ClosedDate IS NULL", Read)
            .Where(i => names.ContainsKey(i.SiteId) && (sites is null || sites.Contains(i.SiteId)))
            .SelectMany(i => Deadlines(i).Where(d => !d.Done).Select(d => new Dashboard.RegulatoryDeadline(Dashboard.RegulatorySource.Incident, $"{i.Reference} {i.Summary}",
                d.What.ToLowerInvariant(), names[i.SiteId], d.Due.Date, (d.Due.Date - today.Date).Days, i.SiteId, i.UnitId, null)))
            .ToList();
    }

    /// <summary>The state agency that regulates x-ray or radioactive material where the site is, from the built-in regulations; null when not known.</summary>
    public static string? AgencyFor(string? state, bool materials)
    {
        if (Compliance.RegulationLibrary.Find(state) is not { } jurisdiction) return null;
        var programs = jurisdiction.Programs;
        var pick = programs.FirstOrDefault(p => p.Scope.Contains(materials ? "material" : "x-ray", StringComparison.OrdinalIgnoreCase)) ?? programs.FirstOrDefault();
        return pick?.Agency;
    }
}
