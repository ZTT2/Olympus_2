using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A choice of the Dosimetry scope chip: every site (Site null) or one site.</summary>
public sealed record DoseScopeOption(Sites? Site, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// Dosimetry (physicist applications): a cross-site lens over the patient dose reports for radiography, fluoroscopy, CT and
/// fetal dose (DOS-01). It opens on All sites; the scope chip in the page header narrows it to one site. The filter bar holds
/// the search, the chips (Above notification level, Fetal dose, This year, Exam type) and the view switch (List · Levels ·
/// Timeline · Dose Monitoring); the chart is built only while Levels or Timeline is shown (DOS-07). The list is grouped by
/// exam month and shows patient initials and the last four MRN digits (DOS-09); the detail pane, shown only while a report is
/// selected, has the full details, one action bar (DOS-05) and Open in Site Workspace (the hub hand-off).
/// </summary>
public partial class DosimetryViewModel : PageViewModel, IKeptPage
{
    /// <summary>The page header's lead.</summary>
    public const string Lead = "Patient dose reports for every site, with the practice's notification levels.";

    public const string AllSites = "All sites";

    // Filter chip keys (also the names in saved views).
    public const string ChipAbove = "Above", ChipNotNotified = "NotNotified", ChipFetal = "Fetal", ChipThisYear = "ThisYear", ChipExamType = "ExamType";

    // The view switch's modes.
    public const string ViewList = "List", ViewLevels = "Levels", ViewTimeline = "Timeline", ViewMonitoring = "Dose Monitoring";

    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    private Dictionary<int, Units> _units = new();
    private DoseLevelTable _levels = DoseLevelTable.Empty;

    /// <summary>The levels of the chart and Dose Monitoring: the scope site's own where it has them (DOS.11), else the practice's.</summary>
    private IReadOnlyList<double> ScopeLevels(string examType) => _levels.For(SelectedSite?.SiteID, examType);

    public DosimetryViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<DoseReportEditorView, DoseReportEditorViewModel>();
        Dialog.Register<DoseCompareView, DoseCompareViewModel>();
        Dialog.Register<DisplayFactorsView, DisplayFactorsViewModel>();
        Dialog.Register<DoseExplainerView, DoseExplainerViewModel>();   // B3.09
        Toast = new ToastManager();

        Filters.AddToggle(ChipAbove, "Above notification level", FilterChip.Bad);
        Filters.AddToggle(ChipNotNotified, "Not notified", FilterChip.Bad);
        Filters.AddToggle(ChipFetal, "Fetal dose");
        Filters.AddToggle(ChipThisYear, "This year");
        Filters.AddChoice(ChipExamType, "Exam type", DoseReport.ExamTypes);
        Filters.SetViewModes(ViewList, ViewLevels, ViewTimeline, ViewMonitoring);
        Filters.Changed += (_, _) => ApplyFilter();
        Filters.PropertyChanged += OnFiltersPropertyChanged;

        // Grouped by exam month (newest first); the exam date is each row's own text. Patient and MRN are masked in the list
        // (DOS-09): the detail pane shows them in full.
        Source = GridColumns.Grouped(Groups, "Exam month / exam date")
            .WithItemTrimmedText<DoseReportDisplay>("Site", r => r.SiteName, TrimmedGridColumns.Share(2))
            .WithItemTrimmedText<DoseReportDisplay>("Patient", r => DosePrivacy.Initials(r.Report.PatientName), TrimmedGridColumns.Share())
            .WithItemTrimmedText<DoseReportDisplay>("MRN", r => DosePrivacy.MaskedMrn(r.Report.PatientMrn), TrimmedGridColumns.Share())
            .WithItemTrimmedText<DoseReportDisplay>("Exam type", r => r.Report.ExamType, TrimmedGridColumns.Share())
            .WithItemTrimmedText<DoseReportDisplay>("Result", r => r.LevelValueText, TrimmedGridColumns.Share())
            .WithItemTemplate<DoseReportDisplay>("Level", r => StatusBadgeCell.Create(LevelWord(r.Level), LevelTone(r.Level), r.Level?.Tip),
                r => LevelWord(r.Level), TrimmedGridColumns.Share());
        Source.RowSelection!.SelectionChanged += (_, _) =>
        {
            if (Source.RowSelection?.SelectedItem?.Item is { } item)
            {
                Selected = item;
                _pickedOnChart = false;
            }
            else if (!_keepOffListSelection) Selected = null;
        };
        Items.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasNoItems));
            OnPropertyChanged(nameof(NoMatches));
        };

        LoadSites();
    }

    /// <summary>
    /// Kept between visits (page lifetime): on return the sites and the scope's reports are read again, keeping the scope,
    /// the filter bar, the view and the selected report (a site deleted meanwhile falls back to All sites).
    /// </summary>
    public void RefreshOnReturn() => LoadSites();

    private void LoadSites() =>
        _ = Loading.Run("the sites",
            () => EquipmentManager.GetSites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            sites =>
            {
                // The same sites (a kept page's return): the list and the scope stay, so the scope chip never resets the
                // selection (CODEBASE §14.3, ReplaceAll), and only the reports are read again.
                if (_sitesLoaded && Sites.Select(s => (s.SiteID, s.Name)).SequenceEqual(sites.Select(s => (s.SiteID, s.Name))))
                {
                    TagChip.Refresh();
                    GroupChip.Refresh();
                    Refresh();
                    return;
                }

                _sitesLoaded = true;
                TagChip.Refresh();
                GroupChip.Refresh();
                var keep = SelectedSite?.SiteID;   // read here, not captured: Retry runs this again later
                Sites.ReplaceAll(sites);
                ScopeOptions.ReplaceAll(new[] { new DoseScopeOption(null, AllSites) }
                    .Concat(sites.Select(s => new DoseScopeOption(s, s.Name ?? "Site"))));
                _selectedSite = Sites.FirstOrDefault(s => s.SiteID == keep);
                SelectedScope = ScopeOptions.FirstOrDefault(o => o.Site?.SiteID == _selectedSite?.SiteID) ?? ScopeOptions[0];
                OnPropertyChanged(nameof(SelectedSite));
                OnPropertyChanged(nameof(IsAllSites));
                OnPropertyChanged(nameof(ScopeLabel));
                OnPropertyChanged(nameof(EmptyTitle));
                Refresh();
            });

    private bool _sitesLoaded;

    /// <summary>The Tag chip (Q70): a dose report has the tags of its site.</summary>
    private TagFilter TagChip => field ??= new TagFilter(Filters);

    /// <summary>The Site group chip.</summary>
    private SiteGroupFilter GroupChip => field ??= new SiteGroupFilter(Filters);

    public BulkObservableCollection<Sites> Sites { get; } = new();

    /// <summary>The scope chip's choices: All sites, then each site.</summary>
    public BulkObservableCollection<DoseScopeOption> ScopeOptions { get; } = new();

    public BulkObservableCollection<DoseReportDisplay> Items { get; } = new();

    /// <summary>The rows of the grid: the reports that match the filters, grouped by exam month.</summary>
    public BulkObservableCollection<GroupRow<DoseReportDisplay>> Groups { get; } = new();

    public HierarchicalTreeDataGridSource<GroupRow<DoseReportDisplay>> Source { get; }

    /// <summary>The filter bar: search (MRN, patient, exam type, site), chips, the view switch and the result count.</summary>
    public FilterBarState Filters { get; } = new();

    public bool CanEdit => HomeViewModel.CanOpenPhysicistApplications;

    /// <summary>The scope chip's choice.</summary>
    [ObservableProperty] private DoseScopeOption? _selectedScope;

    partial void OnSelectedScopeChanged(DoseScopeOption? value)
    {
        if (value is not null) SelectedSite = value.Site;   // null while the choices are replaced
    }

    private Sites? _selectedSite;

    /// <summary>The site the page is narrowed to; null for All sites.</summary>
    public Sites? SelectedSite
    {
        get => _selectedSite;
        set
        {
            if (ReferenceEquals(_selectedSite, value)) return;
            _selectedSite = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsAllSites));
            OnPropertyChanged(nameof(ScopeLabel));
            OnPropertyChanged(nameof(EmptyTitle));
            if (SelectedScope?.Site?.SiteID != value?.SiteID)
                SelectedScope = ScopeOptions.FirstOrDefault(o => o.Site?.SiteID == value?.SiteID);
            Refresh();
        }
    }

    public bool IsAllSites => SelectedSite is null;

    /// <summary>The site's name, else the group's, else "All sites" (the return chip, the chart hint).</summary>
    public string ScopeLabel => SelectedSite?.Name ?? GroupChip.Chosen ?? AllSites;

    /// <summary>The scope's reports have loaded and there are none (the empty state over the list).</summary>
    public bool HasNoItems => _reportsLoaded && Items.Count == 0;

    /// <summary>The scope has reports but the filters hide all of them.</summary>
    public bool NoMatches => Items.Count > 0 && Filters.HasActiveFilters && _shownCount == 0;

    /// <summary>The empty state's title for the scope.</summary>
    public string EmptyTitle => IsAllSites ? "No dose reports yet" : "No dose reports for this site yet";

    private int _shownCount;

    /// <summary>Clears the search and every chip (Clear Filters on the "no match" state).</summary>
    [RelayCommand]
    private void ClearFilter() => Filters.ClearAll();

    // ------------------------------------------------------------------ chips

    private static bool Keep(DoseReportDisplay r, FilterQuery q) =>
        q.Matches(r.Report.PatientMrn, r.Report.PatientName, r.Report.ExamType, r.SiteName)
        && (!q.IsOn(ChipAbove) || r.Level?.IsAbove == true)
        && (!q.IsOn(ChipNotNotified) || r.IsNotNotified)
        && (!q.IsOn(ChipFetal) || r.Report.ExamType == DoseReport.Fetal)
        && (!q.IsOn(ChipThisYear) || r.Report.ExamDate.Year == DateTime.Today.Year)
        && (q.ValueOf(ChipExamType) is not { } type || r.Report.ExamType == type);

    /// <summary>The chips' counts over the scope's reports (no count before the reports are known).</summary>
    private void UpdateChipCounts()
    {
        Filters.Chip(ChipAbove)!.Count = _reportsLoaded ? Items.Count(r => r.Level?.IsAbove == true) : null;
        Filters.Chip(ChipNotNotified)!.Count = _reportsLoaded ? Items.Count(r => r.IsNotNotified) : null;
        Filters.Chip(ChipFetal)!.Count = _reportsLoaded ? Items.Count(r => r.Report.ExamType == DoseReport.Fetal) : null;
        Filters.Chip(ChipThisYear)!.Count = _reportsLoaded ? Items.Count(r => r.Report.ExamDate.Year == DateTime.Today.Year) : null;
    }

    // ------------------------------------------------------------------ view switch and chart

    private void OnFiltersPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilterBarState.HasActiveFilters))
        {
            OnPropertyChanged(nameof(NoMatches));
            OnPropertyChanged(nameof(ChartHint));
        }

        if (e.PropertyName != nameof(FilterBarState.ViewMode)) return;
        foreach (var name in new[]
                 {
                     nameof(IsListView), nameof(IsLevelsView), nameof(IsTimelineView), nameof(IsTimeline), nameof(IsMonitoring),
                     nameof(ShowChart), nameof(ShowReports), nameof(ShowMonitoring), nameof(ChartTitle), nameof(ChartHint),
                     nameof(HasNoMonitoringStudies)
                 })
            OnPropertyChanged(name);
        if (ShowChart) BuildChart(_shown);
        else if (IsMonitoring) LoadMonitoring();
    }

    public bool IsListView => Filters.ViewMode == ViewList;

    /// <summary>The Levels view: each exam type's doses against the practice's notification levels.</summary>
    public bool IsLevelsView
    {
        get => Filters.ViewMode == ViewLevels;
        set
        {
            if (value) Filters.ViewMode = ViewLevels;
        }
    }

    /// <summary>The Timeline view: every report on its exam date.</summary>
    public bool IsTimelineView
    {
        get => Filters.ViewMode == ViewTimeline;
        set
        {
            if (value) Filters.ViewMode = ViewTimeline;
        }
    }

    /// <summary>The chart draws lanes by exam date (Timeline) instead of values against the levels.</summary>
    public bool IsTimeline
    {
        get => IsTimelineView;
        set => Filters.ViewMode = value ? ViewTimeline : ViewLevels;
    }

    /// <summary>The Dose Monitoring view: the RDSR studies by protocol instead of the reports.</summary>
    public bool IsMonitoring
    {
        get => Filters.ViewMode == ViewMonitoring;
        set => Filters.ViewMode = value ? ViewMonitoring : ViewList;
    }

    /// <summary>The chart is shown (and built) only in the Levels and Timeline views (DOS-07).</summary>
    public bool ShowChart => IsLevelsView || IsTimelineView;

    public bool ShowReports => !IsMonitoring;
    public bool ShowMonitoring => IsMonitoring;

    public string ChartTitle => IsTimeline ? "Dose Reports over Time" : "Dose against Notification Levels";

    public string ChartHint => Filters.HasActiveFilters ? $"{ScopeLabel} · reports the filters leave out are dimmed"
        : IsTimeline ? $"{ScopeLabel} · each dot is one report on its exam date · {ChartWindow?.RangeText}"
        : $"{ScopeLabel} · each point is one report · dashed lines are the practice's notification levels";

    [ObservableProperty] private IReadOnlyList<DoseChartSeries> _chartSeries = Array.Empty<DoseChartSeries>();
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ChartHint))] private DoseChartWindow? _chartWindow;

    // The reports the filters keep now (the chart dims the others).
    private IReadOnlyCollection<DoseReportDisplay> _shown = Array.Empty<DoseReportDisplay>();

    /// <summary>Builds the chart's series from the scope's reports, dimming those the filters leave out; only while the chart is shown.</summary>
    private void BuildChart(IReadOnlyCollection<DoseReportDisplay> shown)
    {
        if (!ShowChart) return;
        var kept = shown as ISet<DoseReportDisplay> ?? shown.ToHashSet();
        ChartWindow = DoseChartWindow.For(Items.Select(i => i.Report.ExamDate), DateTime.Today);
        var window = ChartWindow;
        ChartSeries = DoseNotificationLevels.Quantities.Select(q =>
        {
            var levels = ScopeLevels(q.ExamType);
            var points = Items.Where(i => i.Report.ExamType == q.ExamType)
                .Select(r => new DoseChartPoint(r, r.Report.ExamDate, r.Level?.Value, r.Level?.IsAbove == true, !kept.Contains(r)))
                .ToList();
            // DOS.14: the typical values of the radiograph projections the reports name, while Reference Lines is on.
            var references = q.ExamType == DoseReport.Radiography && ShowReferenceLines
                ? Items.Where(i => i.Report.ExamType == DoseReport.Radiography)
                    .Select(i => RadiographyReferenceLevels.For(i.Report.Inputs.TryGetValue(DoseWorksheet.ProjectionKey, out var name) ? name : null))
                    .OfType<RadiographyReferenceLevel>().Distinct().OrderBy(r => r.EsdMgy).ToList()
                : new List<RadiographyReferenceLevel>();
            var scale = DoseChartScale.For(points.Where(p => window.Contains(p.Date)).Select(p => p.Value ?? 0), levels.Concat(references.Select(r => r.EsdMgy)));
            return new DoseChartSeries(q, levels, points, scale) { References = references };
        }).ToList();
        OnPropertyChanged(nameof(ChartHint));
        OnPropertyChanged(nameof(SelectedGaugeScale));
    }

    [RelayCommand]
    private void SelectReport(DoseReportDisplay? report)
    {
        Select(report);
        _pickedOnChart = report is not null;
    }

    // The selected report was picked on the chart: it stays selected while the filters leave it out of the list.
    private bool _pickedOnChart;
}
