using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The site group chosen on the Dashboard: every tile, card and list that is about sites counts that group, and a list they open has the
/// same group. Test equipment belongs to no site, so what counts it says All sites. My day and the visit day's wrap-up are the person's own
/// and stay whole; the team's capacity is the practice's.
/// </summary>
public partial class DashboardViewModel
{
    private void OnGroupChanged()
    {
        BuildOverview();
        LoadCharts();
        ShowGroupRows();
        OnPropertyChanged(nameof(CanMarkAllSeen));
        if (_inputs is not { } inputs) return;
        LoadQcSummary(inputs);
        LoadTurnaround();
        LoadSinceFeed(inputs);
        LoadRegulatoryClock(inputs);
        LoadVisitPlanning(inputs);
    }

    /// <summary>Shows the rows already read again for the chosen group.</summary>
    private void ShowGroupRows()
    {
        ShowClientRequests();
        ShowMyOpenDrafts();
        ShowReviewsForMe();
        ShowCalendarMonth();
        ShowUnbilled();
    }

    private static bool IsIn(IReadOnlySet<int>? sites, int? site) => sites is null || site is { } id && sites.Contains(id);

    private static HashSet<int> UnitsOf(OverviewInputs inputs, IReadOnlySet<int> sites) =>
        inputs.Data.Units.Where(u => IsIn(sites, u.SiteID)).Select(u => u.id).OfType<int>().ToHashSet();

    /// <summary>Before a number that counts every site while a group is chosen; else empty.</summary>
    private string AllSitesMark => GroupChoice.IsActive ? DashboardScope.AllSitesLabel + " · " : string.Empty;

    private IReadOnlyList<ChartCard> MarkAllSites(IReadOnlyList<ChartCard> cards) => !GroupChoice.IsActive ? cards
        : cards.Select(c => c.Title is DashboardCharts.InstrumentsByCalibrationState or DashboardCharts.InstrumentsByCategory
            ? c with { Takeaway = $"{c.Takeaway} · {DashboardScope.AllSitesLabel}" } : c).ToList();

    /// <summary>A page's list of every site, in the group of the number that was clicked (Test Equipment has no sites).</summary>
    private DashboardDestination CrossSiteList(ApplicationPageNames page) =>
        page == ApplicationPageNames.TestEquipment || !GroupChoice.HasOptions ? new DashboardDestination(page)
            : new DashboardDestination(page) { LensView = new ListViewState().With(SiteGroupFilter.Key, GroupChoice.Key) };

    private UnbilledSummary? _allUnbilled;

    /// <summary>The Unbilled visits tile from the last read, for the sites of the chosen group.</summary>
    private void ShowUnbilled()
    {
        if (_allUnbilled is not { } all) return;
        Unbilled = all with { Visits = all.Visits.Where(v => GroupChoice.Keep(v.SiteId)).ToList() };
        ShowTiles();
    }

    /// <summary>The line of QC and follow-ups under the site list.</summary>
    private void LoadQcSummary(OverviewInputs inputs)
    {
        if (GroupChoice.Sites is not { } sites)
        {
            _ = Loading.RunHeavy(QcSummaryLoad, () => inputs.Qc, qc => ApplyFollowUps(inputs.Issues, qc));
            return;
        }

        var units = UnitsOf(inputs, sites);
        _ = Loading.RunHeavy(QcSummaryLoad, () => QualityControl.Summary(inputs.Today, units), qc => ApplyFollowUps(inputs.Issues.Where(i => units.Contains(i.UnitId)).ToList(), qc));
    }

    private const string QcSummaryLoad = "the QC summary";

    /// <summary>Not while a group is chosen: it would also mark the lines of the other sites, which are not on screen.</summary>
    public bool CanMarkAllSeen => !GroupChoice.IsActive;
}
