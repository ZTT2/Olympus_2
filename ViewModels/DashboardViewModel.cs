using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Dashboard (UI/UX wave 4): for seeing, not editing. Tiles, site rows, chart marks and the week strip open what they
/// count in the Site Workspace, a cross-site list or Boards (where tasks are planned and edited, <see cref="BoardsNavigator"/>).
/// </summary>
public partial class DashboardViewModel : PageViewModel, IKeptPage
{
    /* ===== Charts: every chart as a small-multiple card on the page (DSH-08) ===== */

    /// <summary>The charts last loaded, as data (the cards are built from them).</summary>
    public IReadOnlyList<DashboardChart> LoadedCharts { get; private set; } = Array.Empty<DashboardChart>();

    private void ShowCharts(IReadOnlyList<DashboardChart> charts)
    {
        LoadedCharts = charts;
        ChartCards = Arrange(MarkAllSites(Cards(charts)), _state.CardOrder, _state.HiddenCards);
        if (DetailCard is { } open) DetailCard = ChartCards.FirstOrDefault(c => c.Title == open.Title);   // the detail follows a refresh
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitsAndSitesText))]
    private int _siteCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitsAndSitesText))]
    private int _unitCount;

    /// <summary>"18 units · 2 sites".</summary>
    public string UnitsAndSitesText =>
        UnitCount.Plural("unit") + " · " + SiteCount.Plural("site");

    /// <summary>Tooltip of <see cref="UnitsAndSitesText"/>: the units whose test is up to date.</summary>
    public string UpToDateText => $"{UpToDateCount} up to date · sites include archived ones";
    [ObservableProperty] private string _lastUpdated = string.Empty;

    /// <summary>This week's on-call physicist line (B3.03), or null when the rota has none.</summary>
    [ObservableProperty] private string? _onCallText;

    /// <summary>Overlay hosts for the export, Site Map and Workload dialogs and the toasts.</summary>
    [ObservableProperty] private DialogManager _dialog = new();
    [ObservableProperty] private ToastManager _toast = new();

    protected override ToastManager? Toasts => Toast;

    public bool HasUnits => UnitCount > 0;

    /* ===== Tests due: units overdue, never tested or due within 30 days ===== */

    /// <summary>Overdue units, including units never tested.</summary>
    [ObservableProperty] private int _overdueCount;

    [ObservableProperty] private int _dueSoonCount;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpToDateText))]
    private int _upToDateCount;

    /// <summary>Test equipment whose calibration has expired, is due within 30 days, or isn't recorded.</summary>
    public BulkObservableCollection<CalibrationDueItem> DueCalibrations { get; } = new();

    /// <summary>Test equipment whose calibration has expired (part of <see cref="DueCalibrations"/>).</summary>
    public int ExpiredCalibrationCount => DueCalibrations.Count(c => c.IsExpired);

    /// <summary>Test equipment whose calibration is due soon or not recorded (the rest of <see cref="DueCalibrations"/>).</summary>
    public int CalibrationDueCount => DueCalibrations.Count(c => !c.IsExpired);

    private void LoadDueCalibrations() =>
        _ = Loading.RunHeavy(CalibrationsLoad, () => InstrumentManager.GetCalibrationsDue(DateTime.Today), items =>
        {
            DueCalibrations.ReplaceAll(items);
            _calibrationsKnown = true;
            OnPropertyChanged(nameof(ExpiredCalibrationCount));
            OnPropertyChanged(nameof(CalibrationDueCount));
            ShowTiles();
        });

    /// <summary>The units' schedule from the overview's read: the due counts.</summary>
    private void ApplySchedule(IReadOnlyList<DueItem> schedule)
    {
        OverdueCount = schedule.Count(i => i.IsOverdue);
        DueSoonCount = schedule.Count(i => i.IsDueSoon);
        UpToDateCount = schedule.Count(i => i.State == DueState.UpToDate);
    }

    /// <summary>QC and open follow-ups, one quiet line at the foot of the site list.</summary>
    [ObservableProperty] private string? _qcSummary;

    /// <summary>Open follow-ups (the same query and number as the Follow-ups page's "N open").</summary>
    [ObservableProperty] private int _openFollowUpCount;

    /// <summary>Open follow-ups whose site has not been told yet.</summary>
    [ObservableProperty] private int _unreportedFollowUpCount;

    /// <summary>QC summary and the open follow-ups (the Follow-ups page's query) from the overview's read.</summary>
    private void ApplyFollowUps(IReadOnlyList<TestIssue> issues, (int Due, int Missed, int Failed) qc)
    {
        var critical = issues.Count(i => i.Severity == TestIssues.Critical);
        QcSummary = $"QC: {qc.Due} due · {qc.Missed} missed · {qc.Failed} out of limit   |   Follow-ups: {issues.Count} open" +
                    (critical > 0 ? $" ({critical} critical)" : "");
        OpenFollowUpCount = issues.Count;
    }

    /// <summary>
    /// Asks the shell to open another page (a tile's list, a chart mark's list, Resume, Review); the shell opens it as a
    /// search result is opened (<see cref="HomeViewModel.OpenSearchHit"/>).
    /// </summary>
    public event Action<DashboardDestination>? OpenRequested;

    public DashboardViewModel()
    {
        RegisterExportDialogs();
        RegisterPlanningDialogs();
        GroupChoice.Changed += OnGroupChanged;
        Loading.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LoadState.Error)) ShowFailures();
        };
        ReadKeptState();   // the last visit's snapshot paints the tiles at once (DSH-28)
        Refresh();
    }

    private static User CurrentUser => GlobalConfig.currentUser ?? new User();

    public bool IsAdmin => CurrentUser.IsAdministrator;

    /// <summary>Reads everything the Dashboard shows again.</summary>
    [RelayCommand]
    private void Refresh()
    {
        // Staged (DSH-22): the overview (tiles, headline, site rows) first; it starts the charts when it lands. Then the
        // calibrations tile, the calendar, drafts and reviews.
        LoadOverview();
        LoadDueCalibrations();
        LoadCalendar();
        LoadMyOpenDrafts();
        LoadReviewsForMe();
        LoadAwaitingApproval();
    }

    /// <summary>Kept between visits (FND-06): read again, keeping the scope and the "View all" choice.</summary>
    public void RefreshOnReturn() => Refresh();
}
