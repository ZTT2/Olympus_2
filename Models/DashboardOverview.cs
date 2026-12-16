using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>
/// Whose units the Dashboard counts (DSH-02, S8): every unit, the signed-in physicist's own units (their name in the unit's
/// Primary physicist), or one physicist's. Calibrations belong to no physicist and are never scoped.
/// </summary>
public sealed record DashboardScope(string Label, string? Physicist)
{
    public const string AllSitesLabel = "All sites";
    public const string MyUnitsLabel = "My units";

    public static DashboardScope AllSites { get; } = new(AllSitesLabel, null);

    public static DashboardScope MyUnits(string? me) => new(MyUnitsLabel, me ?? string.Empty);

    /// <summary>The colleagues My units covers for today (Q16), one name to a line; their units count as the account's own. Empty otherwise.</summary>
    public string Covered { get; init; } = string.Empty;

    public static DashboardScope Of(string physicist) => new(physicist, physicist);

    /// <summary>The sites of the chosen site group and of the groups in it; null for no group.</summary>
    public IReadOnlySet<int>? SiteIds { get; init; }

    public bool IsAll => Physicist is null && SiteIds is null;

    /// <summary>The unit counts in this scope: always for All sites, else when its Primary physicist is the scope's and its site is in the chosen group.</summary>
    public bool Includes(Units unit) => (SiteIds is null || unit.SiteID is { } site && SiteIds.Contains(site)) && OfPhysicist(unit);

    private bool OfPhysicist(Units unit) =>
        Physicist is null || string.Equals(unit.Owner?.Trim(), Physicist.Trim(), StringComparison.OrdinalIgnoreCase)
        || Covered.Length > 0 && unit.Owner is { } owner && Covered.Split('\n').Contains(owner.Trim(), StringComparer.OrdinalIgnoreCase);

    public override string ToString() => Label;
}

/// <summary>One site of "Sites needing attention" (DSH-06): its units by due state, open follow-ups and expiring documents.</summary>
public sealed record SiteAttention(int SiteId, string Name, int Overdue, int DueSoon, int UpToDate, int OpenFollowUps, int ExpiringDocuments)
{
    public int Units => Overdue + DueSoon + UpToDate;

    public bool NeedsAttention => Overdue + DueSoon + OpenFollowUps + ExpiringDocuments > 0;

    /// <summary>"3 overdue · 2 due soon · 14 up to date".</summary>
    public string Summary => string.Join(" · ", new[]
    {
        Overdue > 0 ? $"{Overdue} overdue" : null,
        DueSoon > 0 ? $"{DueSoon} due soon" : null,
        $"{UpToDate} up to date"
    }.Where(s => s is not null));
}

/// <summary>One modality's units by due state (DSH-12).</summary>
public sealed record ModalityHealth(string Modality, int Overdue, int DueSoon, int UpToDate)
{
    public int Total => Overdue + DueSoon + UpToDate;
}

/// <summary>One physicist's load (DSH-16): units overdue, due within 30 days, due in 31 to 90 days, and open follow-ups.</summary>
public sealed record PhysicistLoad(string Physicist, int Overdue, int Due30, int Due90, int OpenFollowUps)
{
    public int Total => Overdue + Due30 + Due90;
}

/// <summary>One week of the 12-week due horizon (DSH-13): the units falling due that week, by modality.</summary>
public sealed record DueWeek(DateTime WeekStart, IReadOnlyList<ChartValue> ByModality, bool IsThisWeek)
{
    public int Total => ByModality.Sum(v => v.Count);

    public string Label => WeekStart.ToString("d MMM", CultureInfo.CurrentCulture);
}

/// <summary>
/// The Dashboard's numbers from one read of sites, units, the schedule, follow-ups and documents (DSH-21, P4): built once per
/// refresh by <see cref="Build"/> (pure, tested without a database) so the tiles, the headline, the site rows and the charts
/// can never disagree with each other.
/// </summary>
public sealed record DashboardOverview(
    int ScheduledUnits, int UpToDate, int Overdue, int DueSoon, int OpenFollowUps, int Sites,
    IReadOnlyList<SiteAttention> SitesNeedingAttention, IReadOnlyList<ModalityHealth> ByModality,
    IReadOnlyList<PhysicistLoad> Workload, IReadOnlyList<DueWeek> Horizon)
{
    /// <summary>Weeks in the due horizon, this week included.</summary>
    public const int HorizonWeeks = 12;

    /// <summary>Modalities shown in the horizon's stacks; the rest are folded into "Other".</summary>
    public const int HorizonModalities = 4;

    public const string Unassigned = "Unassigned";

    /// <summary>Whole percent of scheduled units that are up to date; null with none scheduled.</summary>
    public int? CompliancePercent => ScheduledUnits == 0 ? null : (int)Math.Floor(100.0 * UpToDate / ScheduledUnits);

    /// <summary>The first day of the week holding <paramref name="day"/> (Sunday, as the calendar).</summary>
    public static DateTime WeekOf(DateTime day) => day.Date.AddDays(-(int)day.DayOfWeek);

    /// <summary>
    /// Builds the overview. <paramref name="schedule"/> is every unit's due item; only units in <paramref name="scope"/> count.
    /// <paramref name="openIssueUnits"/> holds the unit id of each open follow-up, <paramref name="expiringDocumentSites"/> the
    /// site id of each expired or expiring site document.
    /// </summary>
    public static DashboardOverview Build(IReadOnlyList<DueItem> schedule, IReadOnlyList<Sites> sites, IEnumerable<int> openIssueUnits,
        IEnumerable<int> expiringDocumentSites, DashboardScope scope, DateTime today)
    {
        today = today.Date;
        var inScope = schedule.Where(i => i.State is not DueState.Retired && scope.Includes(i.Unit)).ToList();
        var scheduled = inScope.Where(i => i.State is not (DueState.NotScheduled or DueState.Paused)).ToList();
        var unitSite = inScope.Where(i => i.Unit.id is not null).ToDictionary(i => i.Unit.id!.Value, i => i.Unit.SiteID);
        var unitOwner = inScope.Where(i => i.Unit.id is not null).ToDictionary(i => i.Unit.id!.Value, i => OwnerOf(i.Unit));
        var issues = openIssueUnits.Where(unitSite.ContainsKey).ToList();
        var issuesBySite = issues.GroupBy(u => unitSite[u]).Where(g => g.Key is not null).ToDictionary(g => g.Key!.Value, g => g.Count());
        var docsBySite = expiringDocumentSites.GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        // A physicist's scope shows only the documents of sites where they have units; a site group's those of all its sites.
        var scopedSites = scope.IsAll ? null : scope.Physicist is null ? scope.SiteIds : unitSite.Values.Where(s => s is not null).Select(s => s!.Value).ToHashSet();

        var siteRows = sites.Where(s => s.SiteID is not null && (scopedSites is null || scopedSites.Contains(s.SiteID.Value)))
            .Select(s =>
            {
                var id = s.SiteID!.Value;
                var units = scheduled.Where(i => i.Unit.SiteID == id).ToList();
                return new SiteAttention(id, s.Name ?? $"Site {id}", units.Count(i => i.IsOverdue), units.Count(i => i.IsDueSoon),
                    units.Count(i => i.State == DueState.UpToDate), issuesBySite.GetValueOrDefault(id), docsBySite.GetValueOrDefault(id));
            })
            .Where(r => r.NeedsAttention)
            .OrderByDescending(r => r.Overdue).ThenByDescending(r => r.OpenFollowUps).ThenByDescending(r => r.DueSoon)
            .ThenByDescending(r => r.ExpiringDocuments).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var modalities = scheduled.GroupBy(i => Modalities.Normalize(i.Unit.Modality) ?? "Unspecified")
            .Select(g => new ModalityHealth(g.Key, g.Count(i => i.IsOverdue), g.Count(i => i.IsDueSoon), g.Count(i => i.State == DueState.UpToDate)))
            .OrderByDescending(m => m.Overdue).ThenByDescending(m => m.Total).ThenBy(m => m.Modality, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var issuesByOwner = issues.GroupBy(u => unitOwner[u]).ToDictionary(g => g.Key, g => g.Count());
        var workload = scheduled.GroupBy(i => OwnerOf(i.Unit))
            .Select(g => new PhysicistLoad(g.Key, g.Count(i => i.IsOverdue), g.Count(i => i.IsDueSoon),
                g.Count(i => i.State == DueState.UpToDate && i.DaysUntilDue is <= 90), issuesByOwner.GetValueOrDefault(g.Key)))
            .Where(p => p.Total + p.OpenFollowUps > 0)
            .OrderByDescending(p => p.Overdue).ThenByDescending(p => p.Total).ThenBy(p => p.Physicist, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new DashboardOverview(scheduled.Count, scheduled.Count(i => i.State == DueState.UpToDate), scheduled.Count(i => i.IsOverdue),
            scheduled.Count(i => i.IsDueSoon), issues.Count, sites.Count(s => s.SiteID is { } id && (scopedSites is null || scopedSites.Contains(id))),
            siteRows, modalities, workload, BuildHorizon(scheduled, today));
    }

    private static string OwnerOf(Units unit) => string.IsNullOrWhiteSpace(unit.Owner) ? Unassigned : unit.Owner.Trim();

    /// <summary>Units falling due in each of the next <see cref="HorizonWeeks"/> weeks, by modality (the largest few, then Other).</summary>
    private static IReadOnlyList<DueWeek> BuildHorizon(IReadOnlyList<DueItem> scheduled, DateTime today)
    {
        var first = WeekOf(today);
        var end = first.AddDays(7 * HorizonWeeks);
        var due = scheduled.Where(i => i.NextDue is { } d && d.Date >= first && d.Date < end).ToList();
        var top = due.GroupBy(i => Modalities.Normalize(i.Unit.Modality) ?? "Unspecified")
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Take(HorizonModalities).Select(g => g.Key).ToList();
        string Bucket(DueItem i)
        {
            var modality = Modalities.Normalize(i.Unit.Modality) ?? "Unspecified";
            return top.Contains(modality) ? modality : "Other";
        }
        return Enumerable.Range(0, HorizonWeeks).Select(w =>
        {
            var start = first.AddDays(7 * w);
            var week = due.Where(i => i.NextDue!.Value.Date >= start && i.NextDue.Value.Date < start.AddDays(7)).ToList();
            var values = top.Append("Other").Select(m => new ChartValue(m, week.Count(i => Bucket(i) == m))).ToList();
            return new DueWeek(start, values, w == 0);
        }).ToList();
    }
}
