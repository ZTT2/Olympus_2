using Olympus_2.Data;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>
/// One site of a site group today (Q31). <see cref="Scheduled"/> units are in service with a test interval; a unit is up to date
/// while it is not overdue and not "never tested". <see cref="NextDue"/> is the next date to come: an overdue unit counts under Overdue.
/// </summary>
public sealed record SystemSiteRow(int SiteId, string Name, int Units, int Scheduled, int UpToDate, int DueSoon, int Overdue, int OpenFollowUps, DateTime? NextDue)
{
    /// <summary>Rounded down, so 100 % always means every unit; null without a scheduled unit.</summary>
    public int? Percent => HealthSystemCompliance.PercentOf(UpToDate, Scheduled);
}

/// <summary>
/// The compliance of a site group: the sites directly in it (<see cref="OwnSites"/>), the groups in it (<see cref="Groups"/>), both lowest
/// first, and the totals over every site below it. A site is in one group, so no site is counted twice.
/// </summary>
public sealed record SystemCompliance(HealthSystemNode Node, DateTime Day, IReadOnlyList<SystemSiteRow> OwnSites, IReadOnlyList<SystemCompliance> Groups, int OwnArchivedSites)
{
    public HealthSystem System => Node.System;

    /// <summary>Every site in use below the group, lowest first.</summary>
    public IReadOnlyList<SystemSiteRow> Sites { get; } = HealthSystemCompliance.LowestFirst(OwnSites.Concat(Groups.SelectMany(g => g.Sites)));

    /// <summary>The archived sites below the group: left out of every number.</summary>
    public int ArchivedSites => OwnArchivedSites + Groups.Sum(g => g.ArchivedSites);
    public int Units => Sites.Sum(s => s.Units);
    public int Scheduled => Sites.Sum(s => s.Scheduled);
    public int UpToDate => Sites.Sum(s => s.UpToDate);
    public int DueSoon => Sites.Sum(s => s.DueSoon);
    public int Overdue => Sites.Sum(s => s.Overdue);
    public int OpenFollowUps => Sites.Sum(s => s.OpenFollowUps);
    public DateTime? NextDue => Sites.Min(s => s.NextDue);
    public int? Percent => HealthSystemCompliance.PercentOf(UpToDate, Scheduled);
}

/// <summary>Compliance over the sites of a site group (Q31), with the rules of the Dashboard: in service, scheduled, not overdue.</summary>
public static class HealthSystemCompliance
{
    public static int? PercentOf(int upToDate, int scheduled) => scheduled == 0 ? null : (int)Math.Floor(100.0 * upToDate / scheduled);

    internal static List<SystemSiteRow> LowestFirst(IEnumerable<SystemSiteRow> sites) =>
        sites.OrderBy(r => r.Percent ?? 101).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Every site group with its roll-up, each one after the group it is in, from one read of the sites and units. Staff only.</summary>
    public static List<SystemCompliance> ReadAll(DateTime today)
    {
        ClientAccess.EnsureCanEdit();
        var tree = HealthSystemTree.Read();
        if (tree.Nodes.Count == 0) return [];
        var data = SitesAndUnits.Read();
        var due = TestSchedule.GetSchedule(data.Units.ToList(), data.Sites.ToList(), today).Where(d => d.State != DueState.Retired).ToLookup(d => d.Unit.SiteID);
        var followUps = TestIssues.Get().Where(i => i.UnitId > 0).GroupBy(i => i.UnitId).ToDictionary(g => g.Key, g => g.Count());
        var rows = data.Sites.Where(s => s.SiteID is not null).ToLookup(s => tree.GroupOf(s.SiteID)?.System.Id);
        var archived = EquipmentManager.GetAllSites().Where(s => s.IsArchived).ToLookup(s => tree.GroupOf(s.SiteID)?.System.Id);
        var read = new Dictionary<int, SystemCompliance>();
        foreach (var node in Enumerable.Reverse(tree.Nodes))   // the groups in a group come before it
        {
            var groups = node.Children.Select(c => read[c.System.Id]).OrderBy(g => g.Percent ?? 101).ThenBy(g => g.System.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            read[node.System.Id] = new SystemCompliance(node, today.Date, LowestFirst(rows[node.System.Id].Select(s => Row(s, due[s.SiteID], followUps))), groups, archived[node.System.Id].Count());
        }

        return tree.Nodes.Select(n => read[n.System.Id]).ToList();
    }

    private static SystemSiteRow Row(Sites site, IEnumerable<DueItem> due, IReadOnlyDictionary<int, int> followUps)
    {
        var units = due.ToList();
        var scheduled = units.Where(d => d.Unit.IsInService && d.State != DueState.NotScheduled).ToList();
        return new SystemSiteRow(site.SiteID!.Value, site.Name ?? "Site", units.Count, scheduled.Count, scheduled.Count(d => !d.IsOverdue), scheduled.Count(d => d.State == DueState.DueSoon),
            scheduled.Count(d => d.IsOverdue), units.Sum(d => followUps.GetValueOrDefault(d.Unit.id ?? 0)), scheduled.Where(d => !d.IsOverdue && d.NextDue is not null).Min(d => d.NextDue));
    }

    /// <summary>
    /// The group as a spreadsheet: one line per site, a Subtotal line after the sites of each group in it, then the Total.
    /// The Line column says which is which, so a sum over the Site lines counts each site once.
    /// </summary>
    public static string Csv(SystemCompliance compliance)
    {
        static string N(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
        var day = compliance.Day.ToIsoDay();
        IEnumerable<string?[]> Lines(SystemCompliance group) =>
            group.OwnSites.Select(s => new[] { group.Node.Path, s.Name, "Site", N(s.Units), N(s.Scheduled), N(s.UpToDate), N(s.Percent), N(s.DueSoon), N(s.Overdue), N(s.OpenFollowUps), s.NextDue?.ToIsoDay(), day })
                .Concat(group.Groups.SelectMany(Lines))
                .Append([group.Node.Path, "All sites", group == compliance ? "Total" : "Subtotal", N(group.Units), N(group.Scheduled), N(group.UpToDate), N(group.Percent), N(group.DueSoon), N(group.Overdue),
                    N(group.OpenFollowUps), group.NextDue?.ToIsoDay(), day]);
        return CsvWriter.Build(["Site group", "Site", "Line", "Units", "Scheduled units", "Up to date", "Up to date %", "Due soon", "Overdue", "Open follow-ups", "Next due", "As of"], Lines(compliance));
    }
}
