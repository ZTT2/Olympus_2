using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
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
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A stat tile over the Dosimetry list: a count (or value) for the site; a click filters the list by it.</summary>
public sealed partial class DoseStatTile : ObservableObject
{
    public DoseStatTile(string id, string label)
    {
        Id = id;
        Label = label;
    }

    public string Id { get; }
    public string Label { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _value = "0";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _hint = string.Empty;

    /// <summary>The value is drawn in the warning colour (reports above a notification level).</summary>
    [ObservableProperty] private bool _isWarning;

    /// <summary>The tile filters the list.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private bool _isActive;

    public string AccessibleName => $"{Label}: {Value}. {Hint}. " + (IsActive ? "Showing only these reports; click to show all." : "Click to show only these reports.");
}

/// <summary>
/// Dosimetry (physicist applications): patient dose estimates for radiography, fluoroscopy, CT and fetal dose,
/// filed by site. Each report names the patient (MRN) and the unit(s) used; the site is the main filter. Over the list:
/// four stat tiles that filter it, and a chart (View switch: Levels · Timeline) that draws each report against the
/// practice's dose notification levels (the notification-levels decision). The detail pane is shown only while a report is selected (the detail-pane rule).
/// </summary>
public partial class DosimetryViewModel : PageViewModel
{
    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    private Dictionary<int, Units> _units = new();
    private IReadOnlyDictionary<string, IReadOnlyList<double>> _levels = new Dictionary<string, IReadOnlyList<double>>();

    public const string TileThisYear = "year";
    public const string TileAbove = "above";
    public const string TileFetal = "fetal";
    public const string TileCt = "ct";

    public DosimetryViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<DoseReportEditorView, DoseReportEditorViewModel>();
        Toast = new ToastManager();
        Tiles = new[]
        {
            new DoseStatTile(TileThisYear, "Reports this year"), new DoseStatTile(TileAbove, "Above a level"),
            new DoseStatTile(TileFetal, "Fetal dose cases"), new DoseStatTile(TileCt, "Highest CT DLP")
        };
        // Grouped by exam type; the exam date is each row's own text. The columns share the width (patient twice the
        // others), so MRN, result and level spread across the table instead of crowding its right edge.
        Source = GridColumns.Grouped(Groups, "Exam type / exam date")
            .WithItemTrimmedText<DoseReportDisplay>("Patient", r => r.Report.PatientName, TrimmedGridColumns.Share(2))
            .WithItemTrimmedText<DoseReportDisplay>("MRN", r => r.Report.PatientMrn, TrimmedGridColumns.Share())
            .WithItemTrimmedText<DoseReportDisplay>("Result", r => r.LevelValueText, TrimmedGridColumns.Share())
            .WithItemTemplate<DoseReportDisplay>("Level", r => StatusBadgeCell.Create(r.Level?.ChipText, LevelBadgeClass(r.Level)), r => r.Level?.ChipText,
                TrimmedGridColumns.Share());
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

        _ = Loading.Run("the sites",
            () => EquipmentManager.GetSites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            sites =>
            {
                var keep = SelectedSite?.SiteID;   // read here, not captured: Retry runs this again later
                Sites.ReplaceAll(sites);
                SelectedSite = Sites.FirstOrDefault(s => s.SiteID == keep) ?? Sites.FirstOrDefault();
            });
    }

    public BulkObservableCollection<Sites> Sites { get; } = new();
    public BulkObservableCollection<DoseReportDisplay> Items { get; } = new();

    /// <summary>The rows of the grid: the reports that match the filters, grouped by exam type.</summary>
    public BulkObservableCollection<GroupRow<DoseReportDisplay>> Groups { get; } = new();

    public HierarchicalTreeDataGridSource<GroupRow<DoseReportDisplay>> Source { get; }

    /// <summary>The four stat tiles, in order: reports this year, above a notification level, fetal dose cases, highest CT DLP.</summary>
    public IReadOnlyList<DoseStatTile> Tiles { get; }

    public bool CanEdit => HomeViewModel.CanOpenPhysicistApplications;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSite), nameof(HasNoItems), nameof(NoMatches))]
    private Sites? _selectedSite;

    public bool HasSite => SelectedSite is not null;

    /// <summary>A site is chosen but has no dose reports (the empty state over the list).</summary>
    public bool HasNoItems => HasSite && Items.Count == 0;

    /// <summary>The site has reports but the filters hide all of them.</summary>
    public bool NoMatches => HasSite && Items.Count > 0 && (IsFiltering || ActiveTile is not null) && _shownCount == 0;

    private int _shownCount;

    /// <summary>The filter box holds text.</summary>
    public bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText);

    partial void OnSelectedSiteChanged(Sites? value)
    {
        SetTile(null);
        Refresh();
    }

    /// <summary>Narrows the site's reports by MRN, patient name or exam type.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsFiltering), nameof(NoMatches))]
    private string? _filterText;

    /// <summary>Clears the filter box and the tile filter.</summary>
    [RelayCommand]
    private void ClearFilter()
    {
        SetTile(null);
        FilterText = string.Empty;
        ApplyFilter();
    }

    partial void OnFilterTextChanged(string? value) => ApplyFilter();

    // ------------------------------------------------------------------ tiles

    /// <summary>The tile that filters the list (its <see cref="DoseStatTile.Id"/>), or null.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasActiveTile), nameof(ActiveTileLabel), nameof(NoMatches))]
    private string? _activeTile;

    public bool HasActiveTile => ActiveTile is not null;

    /// <summary>The active tile's label, shown on the list's "clear" chip.</summary>
    public string ActiveTileLabel => Tiles.FirstOrDefault(t => t.Id == ActiveTile)?.Label ?? string.Empty;

    /// <summary>A click on a tile: show only its reports; a second click shows everything again.</summary>
    [RelayCommand]
    private void ToggleTile(DoseStatTile? tile)
    {
        if (tile is null) return;
        SetTile(ActiveTile == tile.Id ? null : tile.Id);
        ApplyFilter();
    }

    [RelayCommand]
    private void ClearTile()
    {
        SetTile(null);
        ApplyFilter();
    }

    private void SetTile(string? id)
    {
        ActiveTile = id;
        foreach (var t in Tiles) t.IsActive = t.Id == id;
    }

    private bool MatchesTile(DoseReportDisplay r) => ActiveTile switch
    {
        TileThisYear => r.Report.ExamDate.Year == DateTime.Today.Year,
        TileAbove => r.Level?.IsAbove == true,
        TileFetal => r.Report.ExamType == DoseReport.Fetal,
        TileCt => r.Report.ExamType == DoseReport.Ct,
        _ => true
    };

    private void UpdateTiles(string? siteName)
    {
        var all = Items.ToList();
        var thisYear = all.Count(r => r.Report.ExamDate.Year == DateTime.Today.Year);
        Tiles[0].Value = thisYear.ToString(CultureInfo.CurrentCulture);
        Tiles[0].Hint = $"{DateTime.Today.Year.ToString(CultureInfo.InvariantCulture)} · {siteName}";

        var above = all.Where(r => r.Level?.IsAbove == true).ToList();
        Tiles[1].Value = above.Count.ToString(CultureInfo.CurrentCulture);
        Tiles[1].IsWarning = above.Count > 0;
        Tiles[1].Hint = above.Count > 0
            ? string.Join(", ", above.Select(r => r.Report.ExamType).Distinct().OrderBy(t => Array.IndexOf(DoseReport.ExamTypes.ToArray(), t)))
            : _levels.Values.Any(l => l.Count > 0) ? "None above a level" : "No notification level set";

        var fetal = all.Where(r => r.Report.ExamType == DoseReport.Fetal).ToList();
        var fetalLevels = _levels.TryGetValue(DoseReport.Fetal, out var fl) ? fl : Array.Empty<double>();
        Tiles[2].Value = fetal.Count.ToString(CultureInfo.CurrentCulture);
        Tiles[2].Hint = fetal.Count == 0 ? "None" :
            fetalLevels.Count == 0 ? "No notification level set" :
            fetal.Count(r => r.Level?.IsAbove == true) is var n and > 0 ? $"{n} at or above {DoseNotificationLevels.QuantityFor(DoseReport.Fetal).FormatLevel(fetalLevels[0])}" :
            $"All below {DoseNotificationLevels.QuantityFor(DoseReport.Fetal).FormatLevel(fetalLevels[0])}";

        var ct = all.Where(r => r.Report.ExamType == DoseReport.Ct).ToList();
        var ctMax = ct.Select(r => r.Level?.Value).Where(v => v is not null).Select(v => v!.Value).DefaultIfEmpty(double.NaN).Max();
        Tiles[3].Value = double.IsNaN(ctMax) ? "—" : DoseWorksheet.F(ctMax);
        Tiles[3].Hint = (ct.Count == 1 ? "mGy·cm · 1 CT report" : $"mGy·cm · {ct.Count.ToString(CultureInfo.CurrentCulture)} CT reports");
    }

    // ------------------------------------------------------------------ view switch and chart

    /// <summary>The View switch: lanes by exam date (Timeline) instead of values against the levels (Levels).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsLevelsView), nameof(ChartTitle), nameof(ChartHint))]
    private bool _isTimeline;

    public bool IsLevelsView
    {
        get => !IsTimeline;
        set => IsTimeline = !value;
    }

    public string ChartTitle => IsTimeline ? "Dose Reports over Time" : "Dose against Notification Levels";

    public string ChartHint => HasActiveTile ? $"Showing {ActiveTileLabel.ToLower(CultureInfo.CurrentCulture)} · other reports dimmed"
        : IsTimeline ? $"Each dot is one report on its exam date · {ChartWindow?.RangeText}"
        : "Each point is one report · dashed lines are the practice's notification levels";

    [ObservableProperty] private IReadOnlyList<DoseChartSeries> _chartSeries = Array.Empty<DoseChartSeries>();
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ChartHint))] private DoseChartWindow? _chartWindow;

    private void BuildChart(IReadOnlyCollection<DoseReportDisplay> shown)
    {
        ChartWindow = DoseChartWindow.For(Items.Select(i => i.Report.ExamDate), DateTime.Today);
        var window = ChartWindow;
        ChartSeries = DoseNotificationLevels.Quantities.Select(q =>
        {
            var levels = _levels.TryGetValue(q.ExamType, out var l) ? l : Array.Empty<double>();
            var reports = Items.Where(i => i.Report.ExamType == q.ExamType).ToList();
            var points = reports.Select(r => new DoseChartPoint(r, r.Report.ExamDate, r.Level?.Value, r.Level?.IsAbove == true, !shown.Contains(r)))
                .ToList();
            var scale = DoseChartScale.For(points.Where(p => window.Contains(p.Date)).Select(p => p.Value ?? 0), levels);
            return new DoseChartSeries(q, levels, points, scale);
        }).ToList();
        OnPropertyChanged(nameof(ChartHint));
    }

    [RelayCommand]
    private void SelectReport(DoseReportDisplay? report)
    {
        Select(report);
        _pickedOnChart = report is not null;
    }

    // The selected report was picked on the chart: it stays selected while the filters leave it out of the list.
    private bool _pickedOnChart;

    // ------------------------------------------------------------------ selection and detail pane

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(SelectedHeading), nameof(SelectedSubheading), nameof(SelectedValueText),
        nameof(SelectedIsAbove), nameof(SelectedLevelChip), nameof(SelectedLevelBadgeClass), nameof(SelectedHasNoLevel),
        nameof(SelectedGaugeLevels), nameof(SelectedGaugeScale), nameof(SelectedLevelSentence))]
    [NotifyCanExecuteChangedFor(nameof(DuplicateCommand))]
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
    public string SelectedLevelChip => Selected?.Level?.ChipText ?? string.Empty;
    public string? SelectedLevelBadgeClass => LevelBadgeClass(Selected?.Level);
    public bool SelectedHasNoLevel => Selected?.Level?.State == DoseLevelState.NoLevelSet;
    public string SelectedLevelSentence => Selected?.Level?.Sentence ?? string.Empty;

    /// <summary>The gauge's level marks and scale (the selected report's exam type).</summary>
    public IReadOnlyList<double> SelectedGaugeLevels => Selected is { } s && _levels.TryGetValue(s.Report.ExamType, out var l) ? l : Array.Empty<double>();

    public DoseChartScale? SelectedGaugeScale => Selected is not { } s ? null
        : ChartSeries.FirstOrDefault(c => c.ExamType == s.Report.ExamType)?.Scale is { } scale && s.Level?.Value is { } v && v <= scale.Max
            ? scale
            : DoseChartScale.For(new[] { Selected?.Level?.Value ?? 0 }, SelectedGaugeLevels);

    public static string? LevelBadgeClass(DoseLevelCheck? level) => level?.State switch
    {
        DoseLevelState.Above => "Warning",
        null => null,
        _ => "Neutral"
    };

    /// <summary>Closes the detail pane (the selection is cleared).</summary>
    [RelayCommand]
    private void CloseDetail()
    {
        Source.RowSelection?.Clear();
        Selected = null;
        _pickedOnChart = false;
    }

    /// <summary>How many reports the list shows after the filters ("3 of 6"); empty until a site's reports load.</summary>
    [ObservableProperty] private string _shownText = string.Empty;

    [ObservableProperty] private string _summary = string.Empty;

    [RelayCommand]
    public void Refresh()
    {
        var site = SelectedSite;
        if (site?.SiteID != _reportsSiteId)
        {
            // Another site (or none): its reports must never stay on screen under the new one.
            _reportsSiteId = site?.SiteID;
            ReportsLoaded = false;
            _units = new Dictionary<int, Units>();
            Items.Clear();
            Groups.Clear();
            ChartSeries = Array.Empty<DoseChartSeries>();
            ChartWindow = null;
            UpdateTiles(site?.Name);
            Summary = string.Empty;
            ShownText = string.Empty;
            Selected = null;
        }

        if (site?.SiteID is not { } siteId)
        {
            Loading.Forget("the dose reports");
            Summary = "Choose a site";
            return;
        }

        var siteName = site.Name;
        _ = Loading.Run("the dose reports", () =>
        {
            var units = EquipmentManager.GetUnits().Where(u => u.SiteID == siteId && u.id is not null).ToDictionary(u => u.id!.Value);
            return (Units: units, Reports: DoseReports.ForSites(new[] { siteId }), Levels: DoseNotificationLevels.GetAll());
        }, loaded =>
        {
            var keep = Selected?.Report.Id;   // read here, not captured: Retry runs this again later
            _units = loaded.Units;
            _levels = loaded.Levels;
            Items.ReplaceAll(loaded.Reports.Select(r =>
                new DoseReportDisplay(r, siteName, r.UnitIds.Where(loaded.Units.ContainsKey).Select(id => loaded.Units[id]).ToList())
                {
                    Level = DoseNotificationLevels.Check(r, loaded.Levels.TryGetValue(r.ExamType, out var l) ? l : null)
                }));
            ReportsLoaded = true;
            Summary = Items.Count switch { 0 => "0 reports", 1 => "1 report", var n => $"{n} reports" };
            UpdateTiles(siteName);
            Selected = null;
            ApplyFilter();
            Select(Items.FirstOrDefault(i => i.Report.Id == keep));
        });
    }

    // The site the reports were last loaded for, and whether that load has worked. A new report is not offered while
    // the site's units failed to load with its reports: the editor would show a site with no units.
    private int? _reportsSiteId;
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
        }
    }

    /// <summary>A report can be added once a site is chosen and its reports and units have loaded.</summary>
    private bool CanNew => CanEdit && SelectedSite is not null && _reportsLoaded;

    private void ApplyFilter()
    {
        var f = FilterText?.Trim();
        var keep = Selected;
        var shown = Items.Where(r => MatchesTile(r) && (string.IsNullOrEmpty(f) || Matches(r, f))).ToList();
        _shownCount = shown.Count;
        Groups.ReplaceAll(GroupedRows.Build(shown, r => r.ExamDateText, r => r.Report.ExamType, order: DoseReport.ExamTypes));
        ShownText = HasSite && _reportsLoaded ? $"{shown.Count} of {Items.Count}" : string.Empty;
        Source.ExpandAll();
        BuildChart(shown);
        Select(keep is not null && (shown.Contains(keep) || _pickedOnChart) ? keep : null);
        OnPropertyChanged(nameof(NoMatches));
        OnPropertyChanged(nameof(ChartHint));
    }

    private static bool Matches(DoseReportDisplay r, string f) =>
        r.Report.PatientMrn.Contains(f, StringComparison.OrdinalIgnoreCase) ||
        r.Report.PatientName.ContainsText(f) ||
        r.Report.ExamType.Contains(f, StringComparison.OrdinalIgnoreCase);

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

    [RelayCommand(CanExecute = nameof(CanNew))]
    private void New()
    {
        if (!CanNew) return;
        Open(null, copy: false);
    }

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

    private void Open(DoseReport? existing, bool copy)
    {
        var editor = new DoseReportEditorViewModel(Dialog, SelectedSite!, _units.Values.ToList(), existing, copy);
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                Refresh();
                Select(Items.FirstOrDefault(i => i.Report.Id == editor.SavedId));
                NotifyUser("Dosimetry", existing is null || copy ? "Report added" : "Report saved");
            })
            .Show();
    }

    [RelayCommand]
    private void Delete()
    {
        if (!CanEdit || Selected?.Report.Id is not { } id) return;
        Dialog.CreateDialog("Delete this dose report?", $"{Selected.Title} for {Selected.PatientText}. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    if (!Try("Dosimetry", () => DoseReports.Delete(id), "Report deleted", "Could not delete the report.")) return;
                    Refresh();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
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
                return DoseReportService.GeneratePdf(d);
            }));
}

/// <summary>One value of a dose worksheet in the editor.</summary>
public partial class DoseFieldViewModel : ObservableObject
{
    private readonly Action _changed;

    public DoseFieldViewModel(DoseField field, string? value, Action changed)
    {
        Field = field;
        _value = value;
        _changed = changed;
    }

    public DoseField Field { get; }
    public string Label => Field.Optional ? Field.Label : Field.Label + " *";
    public string Unit => Field.Unit;
    public string? Hint => Field.Hint;
    public bool HasHint => !string.IsNullOrWhiteSpace(Field.Hint);

    [ObservableProperty] private string? _value;

    partial void OnValueChanged(string? value) => _changed();
}

/// <summary>
/// Adds or edits a dosimetry report: the patient, the exam, the units used, and a worksheet that calculates the dose
/// as values are typed. Changing the exam type or method keeps any value whose field is still on the worksheet.
/// </summary>
public partial class DoseReportEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly DoseReport? _existing;
    private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="existing">The report to edit, or to copy from when <paramref name="copy"/>; null for a new, empty report.</param>
    /// <param name="copy">A new report with <paramref name="existing"/>'s values and today's exam date (Duplicate Report).</param>
    public DoseReportEditorViewModel(DialogManager dialog, Sites site, IReadOnlyList<Units> siteUnits, DoseReport? existing, bool copy = false)
    {
        _dialog = dialog;
        _existing = copy ? null : existing;
        Site = site;
        _patientMrn = existing?.PatientMrn;
        _patientName = existing?.PatientName;
        _patientDob = existing?.PatientDob?.Date;
        _examDate = (copy ? DateTime.Today : existing?.ExamDate ?? DateTime.Today).Date;
        _physicist = copy ? GlobalConfig.currentUser?.DisplayName ?? existing?.Physicist : existing?.Physicist ?? GlobalConfig.currentUser?.DisplayName;
        _notes = copy ? null : existing?.Notes;
        if (existing is not null)
            foreach (var (k, v) in existing.Inputs) _values[k] = v;
        UnitPicker = new DoseUnitPicker(siteUnits.Select(u => new DoseUnitChoice(u, existing?.UnitIds.Contains(u.id ?? -1) == true)));
        _examType = existing?.ExamType ?? DoseReport.Radiography;
        _method = existing?.Method ?? DoseWorksheet.MethodsFor(_examType).FirstOrDefault();
        BuildFields();
    }

    public Sites Site { get; }
    public string DialogTitle => _existing is null ? $"New Dose Report · {Site.Name}" : $"Edit Dose Report · {Site.Name}";
    public IReadOnlyList<string> ExamTypes => DoseReport.ExamTypes;
    /// <summary>The "Units used" dropdown: the site's units grouped by modality group, with search and chips.</summary>
    public DoseUnitPicker UnitPicker { get; }

    public ObservableCollection<DoseUnitChoice> Units => UnitPicker.Choices;
    public bool HasNoUnits => UnitPicker.HasNone;

    [ObservableProperty] private string? _patientMrn;
    [ObservableProperty] private string? _patientName;
    [ObservableProperty] private DateTime? _patientDob;
    [ObservableProperty] private DateTime? _examDate;
    [ObservableProperty] private string? _physicist;
    [ObservableProperty] private string? _notes;

    [ObservableProperty] private string _examType;

    partial void OnExamTypeChanged(string value)
    {
        Methods = DoseWorksheet.MethodsFor(value);
        Method = Methods.FirstOrDefault();
    }

    [ObservableProperty] private IReadOnlyList<string> _methods = Array.Empty<string>();
    [ObservableProperty] private string? _method;

    partial void OnMethodChanged(string? value) => BuildFields();

    public ObservableCollection<DoseFieldViewModel> Fields { get; } = new();

    [ObservableProperty] private IReadOnlyList<string> _steps = Array.Empty<string>();
    [ObservableProperty] private IReadOnlyList<string> _resultLines = Array.Empty<string>();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    public bool HasProblem => !string.IsNullOrWhiteSpace(Problem);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _patientMrnError;
    [ObservableProperty] private string? _patientDobError;
    [ObservableProperty] private string? _examDateError;

    partial void OnPatientMrnChanged(string? value) => PatientMrnError = null;
    partial void OnPatientDobChanged(DateTime? value) => PatientDobError = null;
    partial void OnExamDateChanged(DateTime? value) => ExamDateError = null;

    public int? SavedId { get; private set; }

    /// <summary>The last calculation (kept up to date as values change).</summary>
    public DoseCalculation Calculation { get; private set; } = new(new Dictionary<string, double?>(), Array.Empty<string>(), "Enter the values.");

    private void BuildFields()
    {
        if (Methods.Count == 0) Methods = DoseWorksheet.MethodsFor(ExamType);
        foreach (var f in Fields) _values[f.Field.Key] = f.Value;
        Fields.Clear();
        foreach (var field in DoseWorksheet.FieldsFor(ExamType, Method))
            Fields.Add(new DoseFieldViewModel(field, _values.TryGetValue(field.Key, out var v) ? v : null, Recalculate));
        Recalculate();
    }

    private Dictionary<string, string?> CurrentInputs()
    {
        var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Fields)
            if (!string.IsNullOrWhiteSpace(f.Value)) inputs[f.Field.Key] = f.Value!.Trim();
        return inputs;
    }

    private void Recalculate()
    {
        Calculation = DoseWorksheet.Calculate(ExamType, Method, CurrentInputs(), typed: true);
        Steps = Calculation.Steps;
        ResultLines = DoseWorksheet.ResultLines(Calculation.Results, Calculation);
        Problem = Calculation.Problem;
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = PatientMrnError = PatientDobError = ExamDateError = null;
        if (ExamDate?.Date is not { } examDate)
        {
            ValidationMessage = ExamDateError = "Required: Exam date";
            return;
        }

        var dob = PatientDob?.Date;

        Recalculate();
        if (!Calculation.IsComplete)
        {
            ValidationMessage = Calculation.Problem ?? "The calculation isn't complete.";
            return;
        }

        var report = new DoseReport
        {
            Id = _existing?.Id, SiteId = Site.SiteID ?? 0, PatientMrn = PatientMrn?.Trim() ?? string.Empty, PatientName = PatientName,
            PatientDob = dob, ExamType = ExamType, ExamDate = examDate, Physicist = Physicist, Method = Method, Notes = Notes,
            Inputs = CurrentInputs(),
            Results = Calculation.Results.ToDictionary(r => r.Key, r => r.Value, StringComparer.OrdinalIgnoreCase),
            UnitIds = UnitPicker.SelectedIds.ToList()
        };
        if (DoseReports.Problem(report) is { } problem)
        {
            ValidationMessage = problem;
            // The field the problem is about, in DoseReports.Problem's order (site, MRN, exam type, exam date, date of birth).
            if (report.SiteId > 0)
            {
                if (string.IsNullOrWhiteSpace(report.PatientMrn) || report.PatientMrn.Trim().Length > 32) PatientMrnError = problem;
                else if (DoseReport.ExamTypes.Contains(report.ExamType))
                {
                    if (report.ExamDate > DateTime.Today.AddDays(1)) ExamDateError = problem;
                    else if (report.PatientDob is { } born && born > report.ExamDate) PatientDobError = problem;
                }
            }

            return;
        }

        ValidationMessage = Attempt(() => SavedId = DoseReports.Save(report), "Could not save the report.");
        if (ValidationMessage is not null) return;

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    // ------------------------------------------------------------------ Fill from DICOM…

    /// <summary>Opens a file dialog for one DICOM file; set by the view (null path = cancelled).</summary>
    public Func<Task<string?>>? PickDicomFile { get; set; }

    /// <summary>Opens a folder dialog; set by the view (null path = cancelled).</summary>
    public Func<Task<string?>>? PickDicomFolder { get; set; }

    /// <summary>What the last *Fill from DICOM…* filled and kept ("Filled: CTDIvol, kVp, exam date."), or why it filled nothing.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasFillSummary))]
    private string? _fillSummary;

    public bool HasFillSummary => !string.IsNullOrWhiteSpace(FillSummary);

    [ObservableProperty] private bool _isFilling;

    [RelayCommand]
    private async Task FillFromDicomFile()
    {
        if (PickDicomFile is { } pick && await pick() is { } path) await FillFromDicomAsync(path);
    }

    [RelayCommand]
    private async Task FillFromDicomFolder()
    {
        if (PickDicomFolder is { } pick && await pick() is { } path) await FillFromDicomAsync(path);
    }

    /// <summary>Reads the DICOM file or folder off the UI thread and fills the empty values from it (<see cref="ApplyDicom"/>).</summary>
    public async Task FillFromDicomAsync(string path)
    {
        if (IsFilling) return;
        IsFilling = true;
        FillSummary = "Reading the DICOM header…";
        try
        {
            string? problem = null;
            DoseDicomValues? values;
            try
            {
                values = await Task.Run(() => Services.Dicom.DoseHeaderReader.Read(path, out problem));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                values = null;
                problem = "The DICOM could not be read: " + e.Message;
                LogService.Warn("Fill from DICOM could not read the files.", e);
            }
            FillSummary = values is null ? problem : ApplyDicom(values);
        }
        finally
        {
            IsFilling = false;
        }
    }

    /// <summary>
    /// Fills the empty values from a DICOM header: the exam type (only while the worksheet is empty), exam date (a new report's
    /// default date counts as empty), MRN, name, date of birth, the worksheet values and, when empty, the notes (exam description,
    /// patient sex, age, height, weight). Values already entered are kept. Returns the summary shown under the button.
    /// </summary>
    public string ApplyDicom(DoseDicomValues values)
    {
        var filled = new List<string>();
        var kept = new List<string>();

        var worksheetEmpty = Fields.All(f => string.IsNullOrWhiteSpace(f.Value));
        if (DoseDicomFill.ExamTypeToSet(ExamType, worksheetEmpty, values) is { } examType)
        {
            ExamType = examType;
            filled.Add("exam type");
        }

        if (values.StudyDate is { } studyDate)
        {
            if (ExamDate is null || (_existing is null && ExamDate == DateTime.Today))
            {
                if (ExamDate != studyDate.Date) { ExamDate = studyDate.Date; filled.Add("exam date"); }
            }
            else if (ExamDate != studyDate.Date) kept.Add("exam date");
        }

        FillText(PatientMrn, values.PatientId, v => PatientMrn = v, "MRN", filled, kept);
        FillText(PatientName, DoseDicomFill.PersonName(values.PatientName), v => PatientName = v, "name", filled, kept);
        if (values.PatientBirthDate is { } born)
        {
            if (PatientDob is null) { PatientDob = born.Date; filled.Add("date of birth"); }
            else if (PatientDob != born.Date) kept.Add("date of birth");
        }

        var current = Fields.ToDictionary(f => f.Field.Key, f => f.Value, StringComparer.OrdinalIgnoreCase);
        var worksheet = DoseDicomFill.WorksheetValues(Fields.Select(f => f.Field), current, values, filled, kept);
        foreach (var f in Fields)
            if (worksheet.TryGetValue(f.Field.Key, out var v)) f.Value = v;

        var notes = DoseDicomFill.NotesText(values);
        if (notes.Length > 0)
        {
            if (string.IsNullOrWhiteSpace(Notes)) { Notes = notes; filled.Add("notes (exam and patient)"); }
            else if (!Notes.Contains(notes, StringComparison.Ordinal)) kept.Add("notes");
        }

        return DoseDicomFill.Summary(filled, kept, values.IsDoseReport);
    }

    private static void FillText(string? now, string? fromDicom, Action<string> set, string name, List<string> filled, List<string> kept)
    {
        if (string.IsNullOrWhiteSpace(fromDicom)) return;
        if (string.IsNullOrWhiteSpace(now)) { set(fromDicom.Trim()); filled.Add(name); }
        else if (!string.Equals(now.Trim(), fromDicom.Trim(), StringComparison.OrdinalIgnoreCase)) kept.Add(name);
    }
}
