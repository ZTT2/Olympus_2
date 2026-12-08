using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>One physicist's row of the Physicist Workload table (by the units' Primary physicist).</summary>
public sealed record WorkloadRow(string Physicist, int Sites, int Units, int DueIn30, int DueIn90, int Overdue, int OpenDrafts, int OpenFollowUps)
{
    public bool IsUnassigned => Physicist == PhysicistWorkload.Unassigned;
}

/// <summary>One site of the Physicist Workload dialog: its units in use and their primary physicists ("Mixed" when several).</summary>
public sealed record WorkloadSite(int SiteId, string SiteName, int Units, string PhysicistText);

/// <summary>
/// The Physicist Workload view (pure builders plus <see cref="Load"/>): per primary physicist (a unit's Primary physicist
/// field, matched ignoring case and spaces around), the sites and units in use, the units due in the next 30 and 90 days,
/// the overdue (and never-tested) units, the open Draft test sessions and the open follow-ups of those units.
/// Retired units are left out. Nothing is stored.
/// </summary>
public static class PhysicistWorkload
{
    /// <summary>The row of units with no primary physicist.</summary>
    public const string Unassigned = "No primary physicist";

    /// <summary>Shown for a site whose units have different primary physicists.</summary>
    public const string Mixed = "Mixed";

    /// <summary>True when the unit is due within <paramref name="days"/> days of today (due soon or up to date: not overdue, never tested, not scheduled or retired).</summary>
    public static bool IsDueWithin(DueItem item, int days) =>
        item.State is DueState.DueSoon or DueState.UpToDate && item.DaysUntilDue is { } d && d >= 0 && d <= days;

    /// <summary>The name a unit counts under: its Primary physicist, trimmed, or <see cref="Unassigned"/>.</summary>
    public static string PhysicistOf(string? owner) => string.IsNullOrWhiteSpace(owner) ? Unassigned : owner.Trim();

    /// <summary>
    /// One row per primary physicist of <paramref name="schedule"/> (units in use), by name with <see cref="Unassigned"/> last.
    /// <paramref name="draftsByUnit"/> and <paramref name="followUpsByUnit"/> count per unit ID.
    /// </summary>
    public static List<WorkloadRow> Build(IEnumerable<DueItem> schedule, IReadOnlyDictionary<int, int> draftsByUnit,
        IReadOnlyDictionary<int, int> followUpsByUnit) =>
        schedule
            .Where(i => i.State != DueState.Retired)
            .GroupBy(i => PhysicistOf(i.Unit.Owner), StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new WorkloadRow(
                g.Key == Unassigned ? Unassigned : PhysicistOf(g.First().Unit.Owner),
                g.Where(i => i.Unit.SiteID is not null).Select(i => i.Unit.SiteID!.Value).Distinct().Count(),
                g.Count(),
                g.Count(i => IsDueWithin(i, 30)),
                g.Count(i => IsDueWithin(i, 90)),
                g.Count(i => i.IsOverdue),
                g.Sum(i => i.Unit.id is { } id ? draftsByUnit.GetValueOrDefault(id) : 0),
                g.Sum(i => i.Unit.id is { } id ? followUpsByUnit.GetValueOrDefault(id) : 0)))
            .OrderBy(r => r.IsUnassigned ? 1 : 0)
            .ThenBy(r => r.Physicist, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>Every site with units in use, by name, with their primary physicists.</summary>
    public static List<WorkloadSite> Sites(IEnumerable<Units> units, IEnumerable<Sites> sites)
    {
        var inUse = units.Where(u => !u.IsRetired && u.SiteID is not null).ToLookup(u => u.SiteID!.Value);
        return sites.Where(s => s.SiteID is { } id && inUse[id].Any())
            .Select(s =>
            {
                var siteUnits = inUse[s.SiteID!.Value].ToList();
                var names = siteUnits.Select(u => PhysicistOf(u.Owner)).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
                return new WorkloadSite(s.SiteID!.Value, s.Name ?? "Site " + s.SiteID, siteUnits.Count, names.Count == 1 ? names[0] : Mixed);
            })
            .OrderBy(s => s.SiteName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>The workload rows and the sites, read from the database.</summary>
    public static (List<WorkloadRow> Rows, List<WorkloadSite> Sites) Load(DateTime today)
    {
        var units = EquipmentManager.GetUnits();
        var sites = EquipmentManager.GetSites();
        var schedule = TestSchedule.GetSchedule(units.Where(u => !u.IsRetired), sites, today);
        var followUps = TestIssues.Get().GroupBy(i => i.UnitId).ToDictionary(g => g.Key, g => g.Count());
        return (Build(schedule, DraftsByUnit(), followUps), Sites(units, sites));
    }

    /// <summary>The number of Draft test sessions per unit.</summary>
    public static Dictionary<int, int> DraftsByUnit()
    {
        try
        {
            return Db.Query("SELECT UnitID, COUNT(*) FROM TestSessions WHERE Status = $d AND UnitID IS NOT NULL GROUP BY UnitID",
                    r => (Unit: r.GetInt32(0), Count: r.GetInt32(1)), ("$d", TestSession.Draft))
                .ToDictionary(r => r.Unit, r => r.Count);
        }
        catch (SqliteException e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new Dictionary<int, int>();   // no test sessions table in this database yet
        }
    }

    /// <summary>
    /// The physicists a Primary physicist field can be set to: the accounts that can be assigned tasks (full names) and
    /// the names already used on units, by name.
    /// </summary>
    public static List<string> PhysicistNames(IEnumerable<User> accounts, IEnumerable<string?> owners) =>
        accounts.Select(a => a.DisplayName).Concat(owners.Select(o => o?.Trim()))
            .Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}
