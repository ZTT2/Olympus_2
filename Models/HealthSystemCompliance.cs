using Olympus_2.Data;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>
/// One site of a health system today (Q31). <see cref="Scheduled"/> units are in service with a test interval; a unit is up to date
/// while it is not overdue and not "never tested".
/// </summary>
public sealed record SystemSiteRow(int SiteId, string Name, int Units, int Scheduled, int UpToDate, int DueSoon, int Overdue, int OpenFollowUps, DateTime? NextDue)
{
    /// <summary>Rounded down, so 100 % always means every unit; null without a scheduled unit.</summary>
    public int? Percent => HealthSystemCompliance.PercentOf(UpToDate, Scheduled);
}

/// <summary>The compliance of a health system: its sites (lowest first) and the totals over all of them.</summary>
public sealed record SystemCompliance(HealthSystem System, DateTime Day, IReadOnlyList<SystemSiteRow> Sites, int ArchivedSites)
{
    public int Units => Sites.Sum(s => s.Units);
    public int Scheduled => Sites.Sum(s => s.Scheduled);
    public int UpToDate => Sites.Sum(s => s.UpToDate);
    public int DueSoon => Sites.Sum(s => s.DueSoon);
    public int Overdue => Sites.Sum(s => s.Overdue);
    public int OpenFollowUps => Sites.Sum(s => s.OpenFollowUps);
    public int? Percent => HealthSystemCompliance.PercentOf(UpToDate, Scheduled);
}

/// <summary>Compliance over the sites of a health system (Q31), with the rules of the Dashboard: in service, scheduled, not overdue.</summary>
public static class HealthSystemCompliance
{
    public static int? PercentOf(int upToDate, int scheduled) => scheduled == 0 ? null : (int)Math.Floor(100.0 * upToDate / scheduled);

    /// <summary>Every health system with its sites in use, read once. Staff only.</summary>
    public static List<SystemCompliance> ReadAll(DateTime today)
    {
        ClientAccess.EnsureCanEdit();
        var systems = HealthSystems.All();
        if (systems.Count == 0) return [];
        var data = SitesAndUnits.Read();
        var due = TestSchedule.GetSchedule(data.Units.ToList(), data.Sites.ToList(), today);
        var followUps = TestIssues.Get().Where(i => i.UnitId > 0).GroupBy(i => i.UnitId).ToDictionary(g => g.Key, g => g.Count());
        var archived = EquipmentManager.GetAllSites().Where(s => s.IsArchived).ToList();
        return systems.Select(system => new SystemCompliance(system, today.Date,
            data.Sites.Where(s => s.HealthSystemID == system.Id && s.SiteID is not null).Select(s => Row(s, due, followUps))
                .OrderBy(r => r.Percent ?? 101).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            archived.Count(s => s.HealthSystemID == system.Id))).ToList();
    }

    private static SystemSiteRow Row(Sites site, IReadOnlyList<DueItem> due, IReadOnlyDictionary<int, int> followUps)
    {
        var units = due.Where(d => d.Unit.SiteID == site.SiteID && d.State != DueState.Retired).ToList();
        var scheduled = units.Where(d => d.Unit.IsInService && d.State != DueState.NotScheduled).ToList();
        return new SystemSiteRow(site.SiteID!.Value, site.Name ?? "Site", units.Count, scheduled.Count, scheduled.Count(d => !d.IsOverdue), scheduled.Count(d => d.State == DueState.DueSoon),
            scheduled.Count(d => d.IsOverdue), units.Sum(d => followUps.GetValueOrDefault(d.Unit.id ?? 0)), scheduled.Where(d => d.NextDue is not null).Min(d => d.NextDue));
    }

    /// <summary>The page's table as a spreadsheet: one line per site, then the total.</summary>
    public static string Csv(SystemCompliance compliance)
    {
        static string N(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
        return CsvWriter.Build(["Health system", "Site", "Units", "Scheduled units", "Up to date", "Up to date %", "Due soon", "Overdue", "Open follow-ups", "Next due", "As of"],
            compliance.Sites.Select(s => new[] { compliance.System.Name, s.Name, N(s.Units), N(s.Scheduled), N(s.UpToDate), N(s.Percent), N(s.DueSoon), N(s.Overdue), N(s.OpenFollowUps), s.NextDue?.ToIsoDay(), compliance.Day.ToIsoDay() })
                .Append([compliance.System.Name, "All sites", N(compliance.Units), N(compliance.Scheduled), N(compliance.UpToDate), N(compliance.Percent), N(compliance.DueSoon), N(compliance.Overdue), N(compliance.OpenFollowUps), null, compliance.Day.ToIsoDay()]));
    }
}
