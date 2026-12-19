using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// One tile of the tile row (DSH-04, DSH-29): its count (null until known: a skeleton, never 0), its status word, and on All
/// sites its 12-week sparkline and "since a month ago" line (<see cref="DashboardTrend"/>).
/// </summary>
public sealed record DashboardTile(string Key, string Label, int? Count, string Word, string Tone, string Hint,
    IReadOnlyList<double>? Trend = null, string Delta = "", string? Error = null)
{
    /// <summary>Said after the count: " d" for a tile of days (Report turnaround, DSH.05).</summary>
    public string Suffix { get; init; } = string.Empty;

    public bool IsKnown => Count is not null;

    /// <summary>A skeleton until the count is known, unless its read failed (DSH-30: then "Couldn't load" with Retry).</summary>
    public bool ShowsSkeleton => Count is null && Error is null;

    public bool HasError => Count is null && Error is not null;

    public bool HasTrend => Trend is { Count: >= 2 };
    public bool HasDelta => Delta.Length > 0;

    /// <summary>The sparkline's colour: the pill's tone, the first chart colour for Info.</summary>
    public string TrendTone => Tone == "Info" ? "ChartSeries1" : Tone;

    /// <summary>Known but nothing to count yet (a turnaround with no signed report): the count shows as a dash.</summary>
    public bool IsBlank { get; init; }

    public string CountText => IsBlank ? "—" : Count is { } c ? c.ToString(CultureInfo.CurrentCulture) + Suffix : string.Empty;

    public string AccessibleName => Count is { } n ? $"{Label}: {n}{Suffix}, {Word}. Opens the list."
        : Error is not null ? $"{Label}: {Error}" : $"{Label}: loading";
}

/// <summary>One row of "Sites needing attention" (DSH-06): the site, its stacked due-state bar and its pills.</summary>
public sealed record SiteAttentionRow(SiteAttention Site, int ClientRequests)
{
    /// <summary>"Cover for Dana Reyes" when the site, or a unit there, is a covered colleague's (Q16).</summary>
    public string? CoverText { get; init; }
    public bool IsCover => CoverText is not null;
    public IReadOnlyList<BarPart> Parts { get; } =
        [new(Site.Overdue, "Bad"), new(Site.DueSoon, "Warn"), new(Site.UpToDate, "Ok")];

    public bool HasFollowUps => Site.OpenFollowUps > 0;
    public string FollowUpsText => Site.OpenFollowUps.Plural("open follow-up");
    public bool HasDocuments => Site.ExpiringDocuments > 0;
    public string DocumentsText => Site.ExpiringDocuments.Plural("document") + " expiring";
    public bool HasRequests => ClientRequests > 0;
    public string RequestsText => ClientRequests.Plural("client request");

    public string AccessibleName => $"{Site.Name}: {Site.Summary}. Opens the site in the Site Workspace.";
}

/// <summary>One bar, column or point of a chart card (DSH-09, DSH-11): its words, its value label and its bar.</summary>
public sealed record ChartMark(string Chart, string Name, string ValueText, IReadOnlyList<BarPart> Parts, double Maximum, bool CanOpen,
    DateTime? Day = null)
{
    public string AccessibleName => $"{Name}: {ValueText}" + (CanOpen ? ". Opens the list." : string.Empty) + (IsShaded ? "\n" + DaysText : string.Empty);

    /// <summary>The public holidays and time off in a horizon week (Q14), one to a line; the column is shaded when there are any.</summary>
    public string DaysText { get; init; } = string.Empty;
    public bool IsShaded => DaysText.Length > 0;

    /// <summary>A column's short label: a week's day number (its month is on <see cref="MonthLabel"/>), else up to 6 letters.</summary>
    public string ShortName => Chart == "Horizon" && Day is { } d ? d.Day.ToString(CultureInfo.CurrentCulture)
        : Name.Length > 6 ? Name[..6] : Name;

    /// <summary>A week column's month ("Dec") on the first week and where the month changes; empty on the others.</summary>
    public string MonthLabel { get; init; } = string.Empty;

    /// <summary>A mark across the bar (the team's capacity on a horizon week, DSH.04); NaN draws none.</summary>
    public double Marker { get; init; } = double.NaN;

    /// <summary>A week over capacity (DSH.04): its column caption says "+6".</summary>
    public string OverText { get; init; } = string.Empty;

    public bool IsOver => OverText.Length > 0;
}

/// <summary>One small-multiple chart card of the grid (DSH-08): a title, one sentence of takeaway and its marks.</summary>
public sealed record ChartCard(string Title, string Takeaway, IReadOnlyList<ChartMark> Marks, bool IsColumns, string EmptyText,
    double AxisMax = 0)
{
    public bool HasData => Marks.Count > 0;
    public int Columns => Math.Max(1, Marks.Count);

    /// <summary>The bars have a value axis (<see cref="NiceAxis"/>): not a chart of lines, not an empty one.</summary>
    public bool HasAxis => HasData && AxisMax > 0;

    public bool HasRowAxis => HasAxis && !IsColumns;
    public bool HasColumnAxis => HasAxis && IsColumns;

    /// <summary>The axis labels from 0, one per step, without the top (drawn at the right or top edge).</summary>
    public IReadOnlyList<string> AxisSteps => NiceAxis.Ticks(AxisMax).SkipLast(1).Select(Label).ToList();

    public string AxisTop => Label(AxisMax);

    public string AxisBottom => Label(0);

    private static string Label(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);
}

/// <summary>
/// One open draft as a progress bar with its age (DSH-17): days since it was last edited (DSH.12: its last save, else its test
/// date); a draft untouched for more than <see cref="StaleDays"/> days is stale and says so in a pill.
/// </summary>
public sealed record DraftRow(OpenDraft Draft, DateTime Today)
{
    public const int StaleDays = 14;

    public int AgeDays => Math.Max(0, (Today.Date - Draft.LastTouched).Days);
    public bool IsStale => AgeDays > StaleDays;
    public string AgeText => AgeDays switch { 0 => "edited today", 1 => "edited yesterday", var d => $"edited {d} days ago" };

    /// <summary>The pill of a stale draft: "Stale · edited 20 days ago".</summary>
    public string StaleText => "Stale · " + AgeText;
    public IReadOnlyList<BarPart> Parts => [new(Draft.Done, IsStale ? "Warn" : "ChartSeries1")];
    public double Maximum => Math.Max(1, Draft.Total);
}

/// <summary>
/// The Dashboard's overview (UI/UX wave 4): one read of sites and units per refresh feeding the headline, the tiles, the site rows
/// and the charts (DSH-21, DSH-25), the scope chip (DSH-02) and every drill-down into the Site Workspace or a cross-site list.
/// </summary>
public partial class DashboardViewModel
{
    /// <summary>What one refresh read (DSH-21): kept so a scope change re-counts without reading again.</summary>
    private sealed record OverviewInputs(SitesAndUnits Data, List<DueItem> Schedule, List<TestIssue> Issues,
        List<ExpiringSiteDocument> Documents, (int Due, int Missed, int Failed) Qc, DateTime Today)
    {
        public CoverSet Cover { get; init; } = CoverSet.None;
        public HealthSystemTree Groups { get; init; } = HealthSystemTree.Empty;
    }

    private OverviewInputs? _inputs;
    private string? _pendingScope;

    /// <summary>
    /// Shown before the first read lands with no snapshot from the last visit: tiles and headline show skeletons (DSH-29).
    /// With a snapshot they show its numbers at once, marked "refreshing" (DSH-28).
    /// </summary>
    public bool ShowsSkeleton => Overview is null && _snapshot is null;

    /// <summary>The site list and the cards wait for this refresh's read, snapshot or not (lists are not kept).</summary>
    public bool IsReading => Overview is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSkeleton), nameof(IsReading), nameof(SnapshotNote), nameof(ComplianceText), nameof(ComplianceDetail),
        nameof(ComplianceParts), nameof(HasCompliance), nameof(IsFirstRun), nameof(ShowsChartGrid), nameof(ShowsCarousel), nameof(ShowsCardGrid), nameof(IsAllClear), nameof(AllClearText), nameof(SitesTitleCount),
        nameof(ShowsSitesSkeleton), nameof(ShowsChartsSkeleton), nameof(ShowsHeadline), nameof(HasTarget), nameof(TargetMarker), nameof(TargetText),
        nameof(TargetTone))]
    private DashboardOverview? _overview;

    /// <summary>The scope chip's choices (DSH-02): All sites, My units, then each Primary physicist.</summary>
    [ObservableProperty] private IReadOnlyList<DashboardScope> _scopes = [DashboardScope.AllSites];

    [ObservableProperty] private DashboardScope _selectedScope = DashboardScope.AllSites;

    partial void OnSelectedScopeChanged(DashboardScope value)
    {
        if (value is null) return;
        BuildOverview();
        LoadCharts();
    }

    /// <summary>The site group beside the scope: it narrows what the scope counts.</summary>
    public SiteGroupChoice GroupChoice { get; } = new();

    /// <summary>What the numbers, lists and charts count: the chosen scope, in the chosen site group.</summary>
    private DashboardScope Scope => GroupChoice.Sites is { } sites ? SelectedScope with { SiteIds = sites } : SelectedScope;

    [ObservableProperty] private IReadOnlyList<DashboardTile> _tileRow = BlankTiles();

    [ObservableProperty] private IReadOnlyList<SiteAttentionRow> _siteRows = [];

    /// <summary>"View all 31 sites" was pressed (DSH-26): the list shows every site instead of the top <see cref="TopSites"/>.</summary>
    [ObservableProperty] private bool _showAllSites;

    partial void OnShowAllSitesChanged(bool value) => ShowSiteRows();

    [RelayCommand]
    private void ViewAllSites() => ShowAllSites = true;

    public const int TopSites = 8;

    public bool HasMoreSites => !ShowAllSites && (Overview?.SitesNeedingAttention.Count ?? 0) > TopSites;
    public string ViewAllSitesText => $"View all {Overview?.SitesNeedingAttention.Count ?? 0} sites";
    public string SitesTitleCount => Overview is { } o ? o.SitesNeedingAttention.Count.Plural("site") : string.Empty;

    [ObservableProperty] private IReadOnlyList<ChartMark> _modalityMarks = [];
    [ObservableProperty] private IReadOnlyList<ChartMark> _workloadMarks = [];
    [ObservableProperty] private IReadOnlyList<ChartMark> _horizonMarks = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsChartsSkeleton))]
    private IReadOnlyList<ChartCard> _chartCards = [];
    [ObservableProperty] private IReadOnlyList<DraftRow> _draftRows = [];

    /// <summary>The headline's counts: this read's, else the last visit's snapshot (DSH-28).</summary>
    private (int Scheduled, int UpToDate, int DueSoon, int Overdue)? Headline =>
        Overview is { } o ? (o.ScheduledUnits, o.UpToDate, o.DueSoon, o.Overdue)
        : _snapshot is { } s ? (s.Scheduled, s.UpToDate, s.DueSoon, s.Overdue)
        : null;

    public bool HasCompliance => Headline is { Scheduled: > 0 };
    public string ComplianceText => Headline is { Scheduled: > 0 } h ? $"{(int)Math.Floor(100.0 * h.UpToDate / h.Scheduled)}%" : string.Empty;
    public string ComplianceDetail => Headline is { } h ? $"{h.UpToDate} of {h.Scheduled.Plural("unit")} up to date" : string.Empty;

    public IReadOnlyList<BarPart> ComplianceParts => Headline is { } h
        ? [new(h.UpToDate, "Ok"), new(h.DueSoon, "Warn"), new(h.Overdue, "Bad")]
        : [];

    /// <summary>No sites yet (DSH-30): one "Add your first site" card instead of zeros.</summary>
    public bool IsFirstRun => Overview is { Sites: 0 } && _inputs?.Data.Sites.Count is null or 0;

    /// <summary>Sites exist and nothing needs attention (DSH-30): said in the ok colour, unlike "no data yet".</summary>
    public bool IsAllClear => Overview is { Sites: > 0, SitesNeedingAttention.Count: 0 };

    public string AllClearText => Overview is { } o ? $"All {o.UpToDate.Plural("unit")} are up to date" : string.Empty;

    /// <summary>Opens the Site Workspace (the header's primary, Ctrl+Shift+W); the shell sets it.</summary>
    public Action? OpenSiteWorkspace { get; set; }

    [RelayCommand]
    private void OpenWorkspace() => OpenSiteWorkspace?.Invoke();

    private static IReadOnlyList<DashboardTile> BlankTiles() =>
    [
        new("Overdue", "Overdue units", null, "Overdue", "Bad", "Past due or never tested"),
        new("DueSoon", $"Due in {TestSchedule.DueSoonDays} days", null, "Due soon", "Warn", "Units falling due"),
        new("FollowUps", "Open follow-ups", null, "Open", "Info", "Failed tests waiting to be resolved"),
        new("Calibration", "Calibration expired", null, "Expired", "Bad", "Test equipment to recalibrate")
    ];

    /// <summary>
    /// The one read of a refresh (DSH-21): sites and units once, then the schedule, open follow-ups, expiring documents and QC
    /// from that snapshot. The old worklist fields are filled from it and rebuilt once (DSH-25); the charts follow (DSH-22).
    /// </summary>
    private void LoadOverview()
    {
        var user = CurrentUser;
        _ = Loading.RunHeavy(OverviewLoad, () =>
        {
            var today = DateTime.Today;
            var data = SitesAndUnits.Read();
            return new OverviewInputs(data, TestSchedule.GetSchedule(data.Units, data.Sites, today), TestIssues.Get(),
                SiteDocumentManager.GetExpiring(today), Olympus_2.Models.Qc.QualityControl.Summary(today), today) { Cover = WorkCoverStore.For(user, today), Groups = HealthSystemTree.Read() };
        }, ApplyOverviewInputs);
    }

    private void ApplyOverviewInputs(OverviewInputs inputs)
    {
        _inputs = inputs;
        GroupChoice.Use(inputs.Groups);
        SiteCount = inputs.Data.Sites.Count;
        UnitCount = inputs.Data.Units.Count;
        OnCallText = Models.OnCallRota.SummaryFor(Models.OnCallRota.ForWeek(DateTime.Today));
        LastUpdated = "Last updated " + DateTime.Now.ToString("g", CultureInfo.CurrentCulture);
        OnPropertyChanged(nameof(HasUnits));

        ApplySchedule(inputs.Schedule);
        LoadQcSummary(inputs);
        ShowGroupRows();   // read before the groups were known

        var me = CurrentUser.DisplayName;
        var physicists = inputs.Schedule.Select(i => i.Unit.Owner?.Trim()).Where(o => !string.IsNullOrEmpty(o)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(o => o, StringComparer.CurrentCultureIgnoreCase).Select(o => DashboardScope.Of(o!));
        var scopes = new List<DashboardScope> { DashboardScope.AllSites };
        if (!string.IsNullOrWhiteSpace(me)) scopes.Add(DashboardScope.MyUnits(me) with { Covered = string.Join("\n", inputs.Cover.Names) });
        scopes.AddRange(physicists);
        var wanted = _pendingScope ?? SelectedScope.Label;
        _pendingScope = null;
        Scopes = scopes;
        var chosen = scopes.FirstOrDefault(s => s.Label == wanted) ?? DashboardScope.AllSites;
        if (Equals(chosen, SelectedScope))
        {
            BuildOverview();
            LoadCharts();
        }
        else
        {
            SelectedScope = chosen;   // builds and loads the charts
        }
        LoadClientRequests(inputs.Data);
        LoadMoreCards(inputs);
    }

    /// <summary>Counts the overview for the chosen scope from the last read (no database read).</summary>
    private void BuildOverview()
    {
        if (_inputs is not { } inputs) return;
        Overview = DashboardOverview.Build(inputs.Schedule, inputs.Data.Sites, inputs.Issues.Where(i => i.IsOpen).Select(i => i.UnitId),
            inputs.Documents.Select(d => d.Document.SiteId), Scope, inputs.Today);
        ShowSiteWaiting();
        ShowTiles();
        ShowSiteRows();
        var o = Overview;
        var modalityMax = NiceAxis.Max(o.ByModality.Select(m => m.Total).DefaultIfEmpty(0).Max());
        ModalityMarks = o.ByModality.Select(m => new ChartMark("Modality", m.Modality,
            $"{m.Overdue} overdue · {m.DueSoon} due soon · {m.UpToDate} up to date",
            [new(m.Overdue, "Bad"), new(m.DueSoon, "Warn"), new(m.UpToDate, "Ok")], modalityMax, true)).ToList();
        var workMax = NiceAxis.Max(o.Workload.Select(p => p.Total).DefaultIfEmpty(0).Max());
        WorkloadMarks = o.Workload.Select(p => new ChartMark("Workload", p.Physicist,
            $"{p.Overdue} overdue · {p.Due30} due in 30 days · {p.Due90} in 90" + (p.OpenFollowUps > 0 ? $" · {p.OpenFollowUps.Plural("follow-up")}" : ""),
            [new(p.Overdue, "Bad"), new(p.Due30, "Warn"), new(p.Due90, "ChartSeries1")], workMax, p.Physicist != DashboardOverview.Unassigned)).ToList();
        var weekMax = NiceAxis.Max(o.Horizon.Select(w => w.Total).DefaultIfEmpty(0).Max());
        HorizonMarks = o.Horizon.Select((w, n) => new ChartMark("Horizon", w.IsThisWeek ? "This week" : "Week of " + w.Label,
            w.Total.Plural("unit") + " due" + (w.Total > 0 ? ": " + string.Join(", ", w.ByModality.Where(v => v.Count > 0).Select(v => $"{v.Name} {v.Count}")) : ""),
            w.ByModality.Select((v, i) => new BarPart(v.Count, $"ChartSeries{i + 1}")).ToList(), weekMax, BoardsNavigator.IsAvailable, w.WeekStart)
        {
            MonthLabel = n == 0 || w.WeekStart.Month != o.Horizon[n - 1].WeekStart.Month
                ? w.WeekStart.ToString("MMM", CultureInfo.CurrentCulture) : string.Empty,
        }).ToList();
        OnPropertyChanged(nameof(HasMoreSites));
        OnPropertyChanged(nameof(ViewAllSitesText));
        LoadCapacity();
        LoadHorizonDays();
        ShowNextActions();
    }

    /// <summary>
    /// The tile row from this read, else from the last visit's snapshot (DSH-28). On All sites each tile carries its trend
    /// (DSH-04) and the counts are kept as today's history entry and the next visit's snapshot.
    /// </summary>
    private void ShowTiles()
    {
        var o = Overview;
        var s = o is null ? _snapshot : null;
        int? calibration = _calibrationsKnown ? ExpiredCalibrationCount : s?.Calibration;
        var today = DateTime.Today;
        if (o is not null && Scope.IsAll) KeepSnapshot(o, today);
        DashboardTile Tile(string key, string label, int? count, string word, string tone, string hint)
        {
            // A read that failed says so on its own tile (DSH-30); the other tiles stay live.
            var failed = key == "Calibration" ? CalibrationsFailed : OverviewFailed;
            var error = !failed ? null : key == "Calibration" ? "Couldn't load test equipment" : $"Couldn't load {label.ToLowerInvariant()}";
            return Scope.IsAll && count is { } n
                ? new(key, label, count, word, tone, hint, DashboardTrend.Weekly(_state.History, key, today), DashboardTrend.Delta(_state.History, key, n, today), error)
                : new(key, label, count, word, tone, hint, Error: error);
        }
        TileRow = WithoutHidden(
        [
            Tile("Overdue", "Overdue units", o?.Overdue ?? s?.Overdue, "Overdue", "Bad", "Past due or never tested"),
            Tile("DueSoon", $"Due in {TestSchedule.DueSoonDays} days", o?.DueSoon ?? s?.DueSoon, "Due soon", "Warn", "Units falling due"),
            Tile("FollowUps", "Open follow-ups", o?.OpenFollowUps ?? s?.FollowUps, "Open", "Info",
                o is null ? "Failed tests waiting to be resolved"
                : UnreportedFollowUpCount > 0 ? $"{UnreportedFollowUpCount} not yet reported to the site" : "All reported to the sites"),
            Tile("Calibration", "Calibration expired", calibration, "Expired", "Bad",
                AllSitesMark + (_calibrationsKnown ? $"{CalibrationDueCount} more due within {TestInstrument.DueSoonDays} days" : "Test equipment")),
            .. MoreTiles()
        ]);
    }

    private bool _calibrationsKnown;

    private void ShowSiteRows()
    {
        var requests = ClientRequestRows.Where(r => r.Request is not null).GroupBy(r => r.Request!.SiteId).ToDictionary(g => g.Key, g => g.Count());
        var rows = (Overview?.SitesNeedingAttention ?? []).Select(s => new SiteAttentionRow(s, requests.GetValueOrDefault(s.SiteId)) { CoverText = CoverOf(s.SiteId) });
        SiteRows = (ShowAllSites ? rows : rows.Take(TopSites)).ToList();
        OnPropertyChanged(nameof(HasMoreSites));
    }

    /// <summary>The charts after the tiles (DSH-22), off the UI thread, from the same snapshot; units follow the scope.</summary>
    private void LoadCharts()
    {
        if (_inputs is not { } inputs) return;
        var scope = Scope;
        var units = inputs.Data.Units.Where(scope.Includes).ToList();
        var history = scope.SiteIds is null ? null : new ChartHistory(UnitsOf(inputs, scope.SiteIds), scope.SiteIds);
        var hidden = _state.HiddenCards.ToHashSet();   // hidden cards are never computed (DSH-23, DSH-24)
        _ = Loading.RunHeavy(ChartsLoad,
            () => DashboardCharts.Load(units, inputs.Data.Sites, inputs.Today, t => t != DashboardCharts.ByModality && !hidden.Contains(t), history), ShowCharts);
    }

    /// <summary>A site row (Enter or click): the site in the Site Workspace on its Units tab (DSH-06, DSH-07).</summary>
    [RelayCommand]
    private void OpenSite(SiteAttentionRow? row)
    {
        if (row is null || !SiteWorkspaceNavigator.IsAvailable) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(row.Site.SiteId, WorkspaceTabKind.Units) with { ReturnLabel = ReturnLabel });
    }

    private string ReturnLabel => string.Join(" · ", new[] { "Dashboard", SelectedScope.IsAll ? null : SelectedScope.Label, GroupChoice.Chosen }.OfType<string>());

    /// <summary>The Equipment Manager's list on <paramref name="view"/>, in the chosen site group as the number that was clicked.</summary>
    private DashboardDestination Register(ListViewState view) =>
        DashboardDestination.Lens(GroupChoice.IsActive ? view.With(SiteGroupFilter.Key, GroupChoice.Key) : view);

    /// <summary>A tile (DSH-05): the matching cross-site list with its filter set; nothing changes on the Dashboard.</summary>
    [RelayCommand]
    private void OpenTile(DashboardTile? tile)
    {
        switch (tile?.Key)
        {
            case "Overdue":
                OpenRequested?.Invoke(Register(new ListViewState().With(EquipmentRegisterViewModel.OverdueKey, true)));
                break;
            case "DueSoon":
                OpenRequested?.Invoke(Register(new ListViewState().With("Sort", EquipmentRegisterViewModel.SortNextDue)));
                break;
            case "FollowUps":
                OpenRequested?.Invoke(CrossSiteList(ApplicationPageNames.FollowUps));
                break;
            case "Calibration":
                OpenRequested?.Invoke(new DashboardDestination(ApplicationPageNames.TestEquipment));
                break;
            case "Turnaround":
                OpenTurnaroundChart();
                break;
            case "WaitingOnSites":
                OpenRequested?.Invoke(CrossSiteList(ApplicationPageNames.FollowUps));
                break;
            case "Unbilled":
                ExportBillingCommand.Execute(null);
                break;
        }
    }

    /// <summary>The headline (DSH-03): the units that are not up to date, in the Equipment Manager list.</summary>
    [RelayCommand]
    private void OpenCompliance() => OpenTile(TileRow.FirstOrDefault(t => t.Key == "Overdue"));

    /// <summary>A bar, slice, column or point (DSH-09): the list or site it counts.</summary>
    [RelayCommand]
    private void OpenMark(ChartMark? mark)
    {
        if (mark is not { CanOpen: true }) return;
        switch (mark.Chart)
        {
            case "Modality" or DashboardCharts.ByModality or DashboardCharts.OverdueByModality:
                OpenRequested?.Invoke(Register(new ListViewState().With(EquipmentRegisterViewModel.ModalityKey, mark.Name)));
                break;
            case "Workload":
                SelectedScope = Scopes.FirstOrDefault(s => s.Physicist == mark.Name) ?? SelectedScope;
                break;
            case "Horizon" when mark.Day is { } week && BoardsNavigator.IsAvailable:
                BoardsNavigator.OpenWeek(week);   // Boards on that week, to plan it (DSH-13)
                break;
            case DashboardCharts.OverdueBySite or DashboardCharts.BySite or DashboardCharts.TurnaroundBySite:
                if (_inputs?.Data.Sites.FirstOrDefault(s => s.Name == mark.Name)?.SiteID is { } siteId && SiteWorkspaceNavigator.IsAvailable)
                    SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(siteId, WorkspaceTabKind.Units) with { ReturnLabel = ReturnLabel });
                break;
            default:
                if (PageOf(mark.Chart) is { } page) OpenRequested?.Invoke(CrossSiteList(page));
                break;
        }
    }

    /// <summary>The cross-site list a chart's marks open, by chart; null when the chart has no list to open.</summary>
    public static ApplicationPageNames? PageOf(string chart) => chart switch
    {
        DashboardCharts.FollowUpsBySeverity or DashboardCharts.FollowUpsPerMonth or DashboardCharts.FollowUpsByAge => ApplicationPageNames.FollowUps,
        DashboardCharts.InstrumentsByCalibrationState or DashboardCharts.InstrumentsByCategory => ApplicationPageNames.TestEquipment,
        DashboardCharts.QcByResult or DashboardCharts.QcPerWeek => ApplicationPageNames.QualityControl,
        DashboardCharts.DesignsByStatus or DashboardCharts.VerificationsByResult => ApplicationPageNames.Shielding,
        DashboardCharts.DoseReportsPerMonth or DashboardCharts.DoseReportsByExamType => ApplicationPageNames.Dosimetry,
        DashboardCharts.ByMake or DashboardCharts.ByPrimaryPhysicist or DashboardCharts.ByWorkState or DashboardCharts.ByDueState
            => ApplicationPageNames.EquipmentManager,
        _ => null
    };

    /// <summary>Every chart as a small-multiple card (DSH-08) with value labels on each mark (DSH-11).</summary>
    public static IReadOnlyList<ChartCard> Cards(IReadOnlyList<DashboardChart> charts) => charts
        .Where(c => c.Title != DashboardCharts.ByModality)   // shown by due state in its own card (DSH-12)
        .Select(c => Card(c)).ToList();

    /// <param name="everyValue">A mark for every value even when they are all zero (the detail's table of a month range).</param>
    public static ChartCard Card(DashboardChart chart, bool everyValue = false)
    {
        var canOpen = PageOf(chart.Title) is not null || chart.Title is DashboardCharts.OverdueBySite or DashboardCharts.BySite
            or DashboardCharts.TurnaroundBySite or DashboardCharts.OverdueByModality;
        if (chart.Lines is { } lines)
        {
            var marks = lines.Where(l => l.Overall is not null)
                .Select(l => new ChartMark(chart.Title, l.Name, $"{l.Overall} days overall", [], 1, false)).ToList();
            return new ChartCard(chart.Title, chart.Note, chart.HasData ? marks : [], false, chart.EmptyText);
        }
        // The axis top is a nice number at or just above the largest value, so the longest bar fills the plot.
        var max = NiceAxis.Max(chart.Values.Select(v => (double)v.Count).DefaultIfEmpty(0).Max());
        var columns = chart.Kind is DashboardChartKind.Columns or DashboardChartKind.Line;
        var tone = chart.Title.Contains("Overdue", StringComparison.Ordinal) || chart.Title.Contains("Failed", StringComparison.Ordinal) ? "Bad" : "ChartSeries1";
        var list = chart.HasData || everyValue
            ? chart.Values.Select(v => new ChartMark(chart.Title, v.Name, v.Count.ToString(CultureInfo.CurrentCulture),
                [new BarPart(v.Count, tone)], max, canOpen)).ToList()
            : [];
        return new ChartCard(chart.Title, Takeaway(chart), list, columns, chart.EmptyText, max);
    }

    /// <summary>One sentence under a card's title: its note, or where most of the count sits.</summary>
    private static string Takeaway(DashboardChart chart)
    {
        if (chart.IsMeasure || chart.Kind is DashboardChartKind.Columns or DashboardChartKind.Line || !chart.HasData) return chart.Note;
        var total = chart.Values.Sum(v => v.Count);
        var top = chart.Values.MaxBy(v => v.Count)!;
        return $"Most: {top.Name}, {top.Count} of {total}";
    }

    /// <summary>A draft (DSH-17): its unit in the Site Workspace with the draft selected on the Tests tab, where Resume lives.</summary>
    [RelayCommand]
    private void OpenDraft(DraftRow? row)
    {
        if (row?.Draft is not { } draft) return;
        if (draft.SiteId is { } siteId && SiteWorkspaceNavigator.IsAvailable)
            SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Test(siteId, draft.UnitId, draft.SessionId) with { ReturnLabel = ReturnLabel });
        else ResumeDraft(draft);
    }
}
