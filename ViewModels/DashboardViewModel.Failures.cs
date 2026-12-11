using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// Per-card errors (DSH-30): each of the page's reads fills its own cards, and a read that failed says so on those cards
/// ("Couldn't load …" with Retry in place) while the others stay live. The page-level banner stays for the reads that have no
/// card of their own (drafts, reviews, client requests).
/// </summary>
public partial class DashboardViewModel
{
    /// <summary>The tiles' counts, the headline, the site rows and the due-state charts.</summary>
    public const string OverviewLoad = "the overview";

    /// <summary>The Calibration expired tile.</summary>
    public const string CalibrationsLoad = "test equipment calibrations";

    /// <summary>The chart cards and the chart detail.</summary>
    public const string ChartsLoad = "the dashboard charts";

    /// <summary>The calendar (the month of tasks).</summary>
    public const string CalendarLoad = "the calendar";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSkeleton), nameof(ShowsSitesSkeleton))]
    private bool _overviewFailed;

    [ObservableProperty] private bool _calibrationsFailed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsChartsSkeleton))]
    private bool _chartsFailed;

    [ObservableProperty] private bool _calendarFailed;

    /// <summary>The site list's skeleton: the overview has not landed and has not failed.</summary>
    public bool ShowsSitesSkeleton => IsReading && !OverviewFailed;

    /// <summary>The chart grid's skeleton: no chart has landed yet and the read has not failed.</summary>
    public bool ShowsChartsSkeleton => ChartCards.Count == 0 && LoadedCharts.Count == 0 && !ChartsFailed && !IsFirstRun;

    /// <summary>Re-reads which loads failed (the load state's error changed) and redraws the tiles when that changed.</summary>
    private void ShowFailures()
    {
        var tiles = OverviewFailed != Loading.HasFailed(OverviewLoad) || CalibrationsFailed != Loading.HasFailed(CalibrationsLoad);
        OverviewFailed = Loading.HasFailed(OverviewLoad);
        CalibrationsFailed = Loading.HasFailed(CalibrationsLoad);
        ChartsFailed = Loading.HasFailed(ChartsLoad);
        CalendarFailed = Loading.HasFailed(CalendarLoad);
        if (tiles) ShowTiles();
    }
}
