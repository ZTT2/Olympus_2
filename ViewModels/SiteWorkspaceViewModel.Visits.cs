using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>A past visit of a site: the completed tests of its units on one day (SWS-04's Visits tab).</summary>
public sealed record WorkspaceVisit(DateTime Day, IReadOnlyList<WorkspaceSession> Sessions)
{
    public string Key => "v" + Day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    public IReadOnlyList<string> Physicists =>
        Sessions.Select(s => s.Session.Physicist).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim())
            .Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();

    public int UnitCount => Sessions.Select(s => s.Unit.id).Distinct().Count();

    public int WithFailures => Sessions.Count(s => s.HasFailures);
}

/// <summary>
/// The site's Visits tab (SWS-04): its past visits, read from what is stored, the completed tests of the last
/// <see cref="SiteWorkspaceData.SiteTestYears"/> years grouped by day, newest first; so the next visit starts from the last one.
/// Units skipped on a visit are not stored yet, so a visit lists what was tested.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The site's visits, newest first; none on a unit's record.</summary>
    internal static IReadOnlyList<WorkspaceVisit> Visits(WorkspaceRecordData r) => r.Unit is not null
        ? Array.Empty<WorkspaceVisit>()
        : r.Sessions.GroupBy(s => s.Session.TestDate.Date).OrderByDescending(g => g.Key)
            .Select(g => new WorkspaceVisit(g.Key, g.ToList())).ToList();

    private void BuildVisitsList(WorkspaceRecordData r)
    {
        var visits = Visits(r);
        SetList("Visits", $"{visits.Count.Plural("visit")} in the last {SiteWorkspaceData.SiteTestYears} years",
            new[] { new WorkspaceColumn("Visit"), new WorkspaceColumn("Units", 80), new WorkspaceColumn("Physicist", 180), new WorkspaceColumn("Result", 160) },
            visits.Select(v => new WorkspaceRow(v.Key, v.Day.ToIsoDay(),
                string.Join(" · ", v.Sessions.Select(s => Units.MakeModelLabel(s.Unit)).Distinct(StringComparer.CurrentCultureIgnoreCase)), new[]
                {
                    new WorkspaceCell(v.UnitCount.ToString(CultureInfo.CurrentCulture)),
                    new WorkspaceCell(v.Physicists.Count > 0 ? string.Join(", ", v.Physicists) : "—"),
                    VisitResultCell(v)
                })),
            key => VisitDetail(r, key), "No visits yet",
            "Start Visit tests the site's due units one after another. Each day with completed tests shows here.",
            "A visit is a day with completed tests at this site.");
    }

    private static WorkspaceCell VisitResultCell(WorkspaceVisit v) => v.WithFailures > 0
        ? WorkspaceCell.Badge(StatusBadgeCell.Fail, $"{v.WithFailures.Plural("test")} with failures")
        : WorkspaceCell.Badge(StatusBadgeCell.Pass, "No failures");

    private WorkspaceDetail? VisitDetail(WorkspaceRecordData r, string key)
    {
        if (Visits(r).FirstOrDefault(v => v.Key == key) is not { } visit) return null;
        var badges = new List<WorkspaceBadge>
        {
            visit.WithFailures > 0
                ? WorkspaceBadge.Of(StatusBadgeCell.Fail, $"{visit.WithFailures.Plural("test")} with failures")
                : WorkspaceBadge.Of(StatusBadgeCell.Pass, "No failures")
        };
        return new WorkspaceDetail($"Visit on {visit.Day.ToIsoDay()}", r.Site.Name ?? "Site", badges,
            new[]
            {
                new WorkspaceFact("Physicist", visit.Physicists.Count > 0 ? string.Join(", ", visit.Physicists) : null),
                new WorkspaceFact("Units tested", visit.UnitCount.ToString(CultureInfo.CurrentCulture)),
                new WorkspaceFact("Tests", visit.Sessions.Count.ToString(CultureInfo.CurrentCulture))
            },
            new[] { new WorkspaceSection("Tests on this visit", Array.Empty<string>(), visit.Sessions.Select(s => VisitEntry(r, s)).ToList()) },
            visit.Sessions.Select(s => s.Unit).DistinctBy(u => u.id).Take(4)
                .Select(u => WorkspaceAction.Of($"Open {Units.MakeModelLabel(u)}", () => OpenUnit(u, WorkspaceTabKind.Tests)))
                .Prepend(WorkspaceAction.Of("Draft Client Letter…", () => DraftVisitLetter(r, visit), primary: SignedOf(visit).Count > 0))
                .Concat(!ClientAccess.CanEdit(GlobalConfig.currentUser) ? Array.Empty<WorkspaceAction>() : new[] { WorkspaceAction.Of("Sort Photos…", () => SortVisitPhotos(r, visit.Day)) })
                .Concat(PreviousVisit(r, visit) is null ? Array.Empty<WorkspaceAction>() : new[] { WorkspaceAction.Of("Compare with Previous Visit", () => CompareVisits(r, visit)) })
                .ToList());
    }

    /// <summary>Q19: the photos of a past visit, put under the tests that were open when they were taken.</summary>
    internal void SortVisitPhotos(WorkspaceRecordData r, DateTime day, IReadOnlyList<string>? paths = null) =>
        Try("Sort Photos", () => SortPhotosViewModel.Open(Dialog, r.Site, day, ReloadRecord, paths));

    /// <summary>The day of the visit whose details are open, or null: where photos dropped on the page go.</summary>
    internal DateTime? SelectedVisitDay => ClientAccess.CanEdit(GlobalConfig.currentUser) && !IsHostingEditor && _record is { Unit: null } r && SelectedRow?.Key is { } key
        ? Visits(r).FirstOrDefault(v => v.Key == key)?.Day : null;

    internal void DropVisitPhotos(IReadOnlyList<string> paths)
    {
        if (SelectedVisitDay is { } day && _record is { } r) SortVisitPhotos(r, day, paths);
    }

    /// <summary>A test of the visit: its unit first, then the unit history line (suite, pass count, failures).</summary>
    private static WorkspaceEntry VisitEntry(WorkspaceRecordData r, WorkspaceSession s)
    {
        var entry = HistoryEntry(r, s);
        return entry with { Text = $"{Units.MakeModelLabel(s.Unit)} · {entry.Text}" };
    }
}
