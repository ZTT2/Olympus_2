using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The Dosimetry page's reports: reading the scope's reports, the filtered list, the detail pane and its actions.</summary>
public partial class DosimetryViewModel
{
    // ------------------------------------------------------------------ selection and detail pane

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(SelectedHeading), nameof(SelectedSubheading), nameof(SelectedValueText),
        nameof(SelectedIsAbove), nameof(SelectedLevelChip), nameof(SelectedLevelTone), nameof(SelectedLevelWord), nameof(SelectedHasNoLevel),
        nameof(SelectedGaugeLevels), nameof(SelectedGaugeScale), nameof(SelectedLevelSentence), nameof(SelectedNeedsFollowUpPlan))]
    [NotifyCanExecuteChangedFor(nameof(DuplicateCommand), nameof(OpenInSiteWorkspaceCommand))]
    private DoseReportDisplay? _selected;

    public bool HasSelected => Selected is not null;

    /// <summary>The detail pane's title: the selected report's patient (or MRN when the name is blank).</summary>
    public string SelectedHeading => Selected?.Report is not { } r ? "Report"
        : string.IsNullOrWhiteSpace(r.PatientName) ? $"MRN {r.PatientMrn}" : r.PatientName;

    /// <summary>"Fluoroscopy · 2026-10-17 · Cedar Ridge".</summary>
    public string SelectedSubheading => Selected is not { } s ? string.Empty
        : string.Join(" · ", new[] { s.Report.ExamType, s.ExamDateText, s.SiteName }.Where(x => !string.IsNullOrWhiteSpace(x)));

    /// <summary>The level quantity's value, large ("1.8 Gy"), with its name above it.</summary>
    public string SelectedValueText => Selected?.LevelValueText ?? string.Empty;

    public bool SelectedIsAbove => Selected?.Level?.IsAbove == true;

    /// <summary>
    /// An above-level report without a follow-up plan (DOS-05): the action bar's primary is Add Follow-up Plan (it opens the
    /// editor), and Export PDF steps back to a secondary button.
    /// </summary>
    public bool SelectedNeedsFollowUpPlan => SelectedIsAbove && Selected?.HasFollowUpPlan == false;

    /// <summary>The level against the notification levels with the level's value ("Above 1 Gy"): the pill's tooltip.</summary>
    public string SelectedLevelChip => Selected?.Level?.Tip ?? string.Empty;

    /// <summary>The level pill's word: Above level, Below level, No level set (DOS-09).</summary>
    public string? SelectedLevelWord => LevelWord(Selected?.Level);

    public string? SelectedLevelTone => LevelTone(Selected?.Level);
    public bool SelectedHasNoLevel => Selected?.Level?.State == DoseLevelState.NoLevelSet;
    public string SelectedLevelSentence => Selected?.Level?.Sentence ?? string.Empty;

    /// <summary>The gauge's level marks and scale (the selected report's exam type).</summary>
    public IReadOnlyList<double> SelectedGaugeLevels => Selected is { } s ? _levels.For(s.Report.SiteId, s.Report.ExamType) : Array.Empty<double>();

    public DoseChartScale? SelectedGaugeScale => Selected is not { } s ? null
        : ChartSeries.FirstOrDefault(c => c.ExamType == s.Report.ExamType)?.Scale is { } scale && s.Level?.Value is { } v && v <= scale.Max
            ? scale
            : DoseChartScale.For(new[] { Selected?.Level?.Value ?? 0 }, SelectedGaugeLevels);

    /// <summary>The Level pill's word (S5): Above level, Below level, No level set; null for no check.</summary>
    public static string? LevelWord(DoseLevelCheck? level) => level?.State switch
    {
        null => null,
        DoseLevelState.Above => "Above level",
        DoseLevelState.NoLevelSet => "No level set",
        DoseLevelState.NoValue => "No result",
        _ => "Below level"
    };

    /// <summary>The Level pill's tone: Warn above a level, Ok below, Neutral otherwise.</summary>
    public static string? LevelTone(DoseLevelCheck? level) => level?.State switch
    {
        null => null,
        DoseLevelState.Above => StatusBadgeCell.Warn,
        DoseLevelState.NoLevelSet or DoseLevelState.NoValue => StatusBadgeCell.Neutral,
        _ => StatusBadgeCell.Ok
    };

    /// <summary>Closes the detail pane (the selection is cleared).</summary>
    [RelayCommand]
    private void CloseDetail()
    {
        Source.RowSelection?.Clear();
        Selected = null;
        _pickedOnChart = false;
    }

    /// <summary>How many reports the list shows after the filters ("3 of 6"); empty until the reports load.</summary>
    [ObservableProperty] private string _shownText = string.Empty;

    // ------------------------------------------------------------------ reading the reports

    [RelayCommand]
    public void Refresh()
    {
        if (!_sitesLoaded) return;   // the sites load first, then read the reports
        var site = SelectedSite;
        var scope = site?.SiteID ?? 0;
        if (scope != _reportsScope)
        {
            // Another scope: its reports must never stay on screen under the new one.
            _reportsScope = scope;
            ReportsLoaded = false;
            _units = new Dictionary<int, Units>();
            Items.Clear();
            Groups.Clear();
            _shown = Array.Empty<DoseReportDisplay>();
            ChartSeries = Array.Empty<DoseChartSeries>();
            ChartWindow = null;
            ShownText = string.Empty;
            Filters.ResultText = null;
            UpdateChipCounts();
            Selected = null;
            ResetMonitoring();
        }

        var sites = (site is null ? Sites.ToList() : new List<Sites> { site }).Where(s => s.SiteID is not null)
            .ToDictionary(s => s.SiteID!.Value, s => s.Name);
        _ = Loading.Run("the dose reports", () =>
        {
            var units = EquipmentManager.GetUnits().Where(u => u.id is not null && sites.ContainsKey(u.SiteID ?? 0)).ToDictionary(u => u.id!.Value);
            var reports = DoseReports.ForSites(sites.Keys.ToList());
            var told = DoseReportNotifications.ForReports(reports.Select(r => r.Id ?? 0).ToList());
            return (Units: units, Reports: reports, Levels: DoseNotificationLevels.ReadTable(), Told: told, Presets: DoseExamPresets.GetAll());
        }, loaded =>
        {
            var keep = Selected?.Report.Id;   // read here, not captured: Retry runs this again later
            _units = loaded.Units;
            _levels = loaded.Levels;
            _presets = loaded.Presets;
            // A report whose delete waits for its Undo time stays hidden (Services/PendingDeletes).
            Items.ReplaceAll(PendingDeletes.Current.Visible(loaded.Reports, "DoseReports", r => r.Id).Select(r =>
                new DoseReportDisplay(r, sites.TryGetValue(r.SiteId, out var name) ? name : null,
                    r.UnitIds.Where(loaded.Units.ContainsKey).Select(id => loaded.Units[id]).ToList())
                {
                    Level = loaded.Levels.Check(r, sites.TryGetValue(r.SiteId, out var siteName) ? siteName : null),
                    Notifications = r.Id is { } id && loaded.Told.TryGetValue(id, out var told) ? told : Array.Empty<DoseNotificationRecord>()
                }));
            ReportsLoaded = true;
            UpdateChipCounts();
            Selected = null;
            ApplyFilter();
            Select(Items.FirstOrDefault(i => i.Report.Id == keep));
            FillMonitoringUnits();
            LoadMonitoring();
        });
    }

    // The scope the reports were last loaded for (0: all sites), and whether that load has worked. A new report is not offered
    // while the units failed to load with the reports: the editor would show a site with no units.
    private int? _reportsScope;
    private bool _reportsLoaded;

    // A report picked on the chart that the filters leave out of the list stays selected while the list has no row for it.
    private bool _keepOffListSelection;

    private bool ReportsLoaded
    {
        get => _reportsLoaded;
        set
        {
            _reportsLoaded = value;
            NewCommand.NotifyCanExecuteChanged();
            DuplicateCommand.NotifyCanExecuteChanged();
            ImportDoseReportsCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(HasNoItems));
        }
    }

    /// <summary>A report can be added once the scope's reports and units have loaded (in All sites the editor asks for the site).</summary>
    private bool CanNew => CanEdit && _reportsLoaded && Sites.Count > 0;

    /// <summary>The month group of a report: "December 2026".</summary>
    internal static string MonthOf(DoseReportDisplay r) => r.Report.ExamDate.ToString("MMMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>Filters the scope's reports with the filter bar (after the search's typing pause), groups them by month and dims the chart.</summary>
    private void ApplyFilter()
    {
        var query = Filters.Query;
        var keep = Selected;
        var shown = Items.Where(r => Keep(r, query) && TagChip.Keep(query, r.Report.SiteId, null) && GroupChip.Keep(query, r.Report.SiteId)).ToList();
        _shown = shown.ToHashSet();
        _shownCount = shown.Count;
        Groups.ReplaceAll(GroupedRows.Build(shown, r => r.ExamDateText, MonthOf, order: shown.Select(MonthOf).Distinct().ToList()));
        ShownText = _reportsLoaded ? $"{shown.Count} of {Items.Count}" : string.Empty;
        Filters.ResultText = _reportsLoaded ? $"{shown.Count} of {Items.Count.Plural("report")}" : null;
        Source.ExpandAll();
        BuildChart(_shown);
        Select(keep is not null && (_shown.Contains(keep) || _pickedOnChart) ? keep : null);
        OnPropertyChanged(nameof(NoMatches));
        OnPropertyChanged(nameof(ChartHint));
        OnPropertyChanged(nameof(SummaryYears));
        OnPropertyChanged(nameof(CanYearSummary));
        OnPropertyChanged(nameof(ScopeLabel));
        if (IsMonitoring && _monitoringLoaded) ApplyMonitoring();   // the group limits the studies too
    }

    private void Select(DoseReportDisplay? item)
    {
        if (item is null)
        {
            CloseDetail();
            return;
        }

        _keepOffListSelection = true;
        try
        {
            if (!GroupedRows.Select(Source, Groups, r => ReferenceEquals(r, item))) Source.RowSelection?.Clear();
        }
        finally { _keepOffListSelection = false; }

        Selected = item;
        OnPropertyChanged(nameof(SelectedGaugeScale));
    }

    // ------------------------------------------------------------------ actions

    [RelayCommand(CanExecute = nameof(CanNew))]
    private void New()
    {
        if (CanNew) Open(null, copy: false);
    }

    /// <summary>Add Follow-up Plan: the editor, where the plan is its own field.</summary>
    [RelayCommand]
    private void AddFollowUpPlan() => Edit();

    [RelayCommand]
    private void Edit()
    {
        if (CanEdit && Selected is { } s) Open(s.Report, copy: false);
    }

    private bool CanDuplicate => CanNew && Selected is not null;

    /// <summary>A new report with the selected one's values (the exam date is today): for a second exam of the same kind.</summary>
    [RelayCommand(CanExecute = nameof(CanDuplicate))]
    private void Duplicate()
    {
        if (CanDuplicate && Selected is { } s) Open(s.Report, copy: true);
    }

    /// <summary>The site's units the editor offers.</summary>
    private IReadOnlyList<Units> UnitsOf(int? siteId) => _units.Values.Where(u => u.SiteID == siteId).ToList();

    /// <summary>A new report in the scope's site (All sites: the editor asks for the site first), or the report to edit or copy.</summary>
    private void Open(DoseReport? existing, bool copy, bool prefill = false)
    {
        var site = existing is not null ? Sites.FirstOrDefault(s => s.SiteID == existing.SiteId) : SelectedSite;
        var editor = new DoseReportEditorViewModel(Dialog, site, UnitsOf(site?.SiteID), existing, copy, prefill)
        {
            SiteChoices = Sites.ToList(),
            UnitsOf = UnitsOf,
            ProtocolsOf = id => ClinicalProtocols.GetForUnit(id),
            TubeOutputOf = Models.Testing.MeasuredUnitValues.LastTubeOutput,
            DisplayFactorOf = Models.Dosimetry.DisplayFactors.For,
            Presets = _presets,
            EarlierReportsOf = EarlierReportsOf,
            LevelsFor = (siteId, examType) => _levels.For(siteId, examType)
        };
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                Refresh();
                Select(Items.FirstOrDefault(i => i.Report.Id == editor.SavedId));
                NotifyUser("Dosimetry", existing is null || copy || prefill ? "Report added" : "Report saved");
            })
            .Show();
    }

    [RelayCommand]
    private void Delete()
    {
        if (!CanEdit || Selected is not { Report.Id: { } id } report) return;
        Dialog.CreateDialog("Delete this dose report?", $"{report.Title} for {report.PatientText}. You can undo for 10 seconds.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    DeleteWithUndo("Dosimetry", "DoseReports", id, $"dose report {report.Title}",
                        () => DoseReports.Delete(id), Refresh, "Could not delete the report.");
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>The hub hand-off can be offered (a shell listens; not in tests).</summary>
    public bool CanOpenInSiteWorkspace => SiteWorkspaceNavigator.IsAvailable;

    private bool CanOpenSelectedInSiteWorkspace => Selected?.Report.Id is not null && SiteWorkspaceNavigator.IsAvailable;

    /// <summary>
    /// Open in Site Workspace (the hub hand-off, S9): the report's site on its Dosimetry tab with the report selected; the return
    /// chip brings this page back with its scope, filters and selection (a kept page).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenSelectedInSiteWorkspace))]
    private void OpenInSiteWorkspace()
    {
        if (Selected?.Report is not { Id: { } id } report) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.DoseReport(report.SiteId, id) with { ReturnLabel = $"Dosimetry · {ScopeLabel}" });
    }

    /// <summary>Enter on a row: Open in Site Workspace when the hub is there, else Edit.</summary>
    [RelayCommand]
    private void OpenRow()
    {
        if (CanOpenSelectedInSiteWorkspace) OpenInSiteWorkspace();
        else Edit();
    }

    [RelayCommand]
    private async Task ExportPdf(Control? anchor)
    {
        if (Selected is not { } d) return;
        await TryAsync("Dosimetry", async () =>
        {
            if (await SaveDoseReportAsync(anchor, d) is { } saved) NotifyUser("Dosimetry", $"Report saved to {saved}");
        }, failure: "Could not export the report.");
    }

    /// <summary>Asks where to save the dose report PDF and writes it; the saved path, or null when the user cancelled. Throws on failure (callers use <see cref="ViewModelBase.TryAsync"/>).</summary>
    internal static Task<string?> SaveDoseReportAsync(Control? anchor, DoseReportDisplay d) =>
        ExportService.SaveAsync(anchor, "Export dose report", DoseReportService.DefaultFileName(d), ExportService.PdfFile,
            () => Task.Run(() =>
            {
                d.Letterhead = PracticeBrandManager.LoadLetterhead();
                return Olympus_2.Services.Reporting.ReportDocuments.DoseReportPdf(d);
            }));
}
