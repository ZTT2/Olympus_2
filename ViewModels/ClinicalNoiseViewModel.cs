using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Charts;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

/// <summary>
/// Dosimetry › Dose Monitoring › Show: Clinical image noise (CT) (phantomless QA, B4.06): the Measure clinical images switch of the chosen
/// unit (opt-in per unit, off by default), the measured series by unit, protocol, kernel and slice thickness with their global noise level
/// (Christianson et al. 2015) and the shared drift warning, and the picked row's trend. Numbers only: no image or patient detail exists.
/// </summary>
public sealed partial class ClinicalNoiseViewModel : ObservableObject
{
    public const string Citation = "Global noise level: the mode of the local standard deviations (6 mm square kernel) over soft tissue (0–100 HU) " +
                                   "in each image of the series (Christianson et al., AJR 2015;205:W93–W99). It also changes with the patients' size " +
                                   "and the tube current modulation, so compare one protocol over weeks rather than single series; a drift is a " +
                                   "prompt to look (a phantom test, the detector calibration), not a failure.";

    private readonly bool _canEdit;
    private IReadOnlyDictionary<int, Units> _units = new Dictionary<int, Units>();
    private HashSet<int> _monitored = [];
    private bool _applying;
    private FlatTreeDataGridSource<ClinicalNoiseRow>? _source;

    public ClinicalNoiseViewModel(bool canEdit) => _canEdit = canEdit;

    public BulkObservableCollection<ClinicalNoiseRow> Rows { get; } = new();

    public FlatTreeDataGridSource<ClinicalNoiseRow> Source => _source ??= BuildSource();

    /// <summary>The unit chosen in the Dose Monitoring drop-down; null for All units.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnit), nameof(CanSwitch), nameof(SwitchHint))]
    private Units? _unit;

    /// <summary>The chosen unit's clinical images are measured.</summary>
    [ObservableProperty] private bool _isMeasured;

    /// <summary>The row whose trend shows.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Chart), nameof(HasChart))]
    private ClinicalNoiseRow? _selectedRow;

    /// <summary>"12 series · 3 protocols · 1 drifting", or what is missing.</summary>
    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>Why the switch can't be used, or an error.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    public bool HasProblem => !string.IsNullOrEmpty(Problem);
    public bool HasUnit => Unit is not null;
    public bool CanSwitch => _canEdit && Unit is not null;
    public bool HasRows => Rows.Count > 0;
    public XyChart? Chart => SelectedRow is { } row ? ClinicalNoiseTrends.Chart(row) : null;
    public bool HasChart => Chart is not null;

    /// <summary>Under the switch: pick a unit, or who may change it.</summary>
    public string SwitchHint => Unit is null ? "Choose a unit to turn measuring on or off." : _canEdit ? string.Empty : "Only staff accounts can change this.";

    /// <summary>Where the scanner or PACS sends the images: the clinical AE title of this computer's DICOM listener.</summary>
    public string ListenerText
    {
        get
        {
            var settings = DicomListener.Shared.Settings;
            if (settings.TrimmedClinicalAeTitle is not { } ae)
                return "No clinical AE title is set on this computer: set one in Settings › DICOM Listener, then have the scanner or PACS send axial CT series to it.";
            return settings.Enabled
                ? $"The scanner or PACS sends axial CT series to AE title {ae}, port {settings.Port}, on this computer. Images are measured and discarded."
                : $"The clinical AE title is {ae}, but the DICOM listener is off on this computer (Settings › DICOM Listener).";
        }
    }

    public string CitationText => Citation;

    /// <summary>The last load (tests await it).</summary>
    internal Task LoadTask { get; private set; } = Task.CompletedTask;

    /// <summary>Reads the series of these units (off the UI thread) and shows those of <paramref name="unit"/>, or of every unit when null.</summary>
    public Task Load(IReadOnlyDictionary<int, Units> units, Units? unit)
    {
        _units = units;
        Unit = unit;
        var ids = units.Keys.ToList();
        LoadTask = LoadAsync(ids);
        return LoadTask;
    }

    private async Task LoadAsync(List<int> ids)
    {
        try
        {
            var (series, monitored) = await Task.Run(() => (ClinicalNoiseStore.ForUnits(ids), ClinicalNoiseStore.MonitoredUnits()));
            _monitored = monitored;
            Apply(series);
            Problem = null;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Error("Clinical image noise could not be read", e);
            Problem = "The clinical image noise could not be read.";
        }
    }

    private void Apply(List<ClinicalNoiseSeries> series)
    {
        _applying = true;
        IsMeasured = Unit?.id is { } id && _monitored.Contains(id);
        _applying = false;
        var shown = Unit?.id is { } unitId ? series.Where(s => s.UnitId == unitId).ToList() : series;
        var keep = SelectedRow is { } r ? (r.UnitId, r.Protocol, r.Kernel, r.ThicknessMm) : default;
        Rows.ReplaceAll(ClinicalNoiseTrends.Rows(shown, id => _units.TryGetValue(id, out var u) ? ExportService.UnitLabel(u) : "(unit)"));
        SelectedRow = Rows.FirstOrDefault(x => (x.UnitId, x.Protocol, x.Kernel, x.ThicknessMm) == keep);
        var drifting = Rows.Count(x => x.Drift is not null);
        var measuredUnits = _monitored.Count(_units.ContainsKey);
        Summary = shown.Count == 0
            ? (Unit is null
                ? measuredUnits == 0 ? "No unit's clinical images are measured" : "No clinical series measured yet"
                : IsMeasured ? "No clinical series measured yet for this unit" : "This unit's clinical images are not measured")
            : $"{shown.Count.Plural("series", "series")} · {Rows.Count.Plural("protocol")}" + (drifting > 0 ? $" · {drifting} drifting" : string.Empty);
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(ListenerText));
    }

    partial void OnIsMeasuredChanged(bool value)
    {
        if (_applying || Unit?.id is not { } id) return;
        try
        {
            ClinicalNoiseStore.SetMonitored(id, value, GlobalConfig.currentUser?.DisplayName);
            if (value) _monitored.Add(id);
            else _monitored.Remove(id);
            ClinicalNoiseMonitor.Shared.UnitsChanged();
            Problem = null;
        }
        catch (UnauthorizedAccessException e)
        {
            Undo(value, e, e.Message);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Undo(value, e, "The change could not be saved.");
        }
    }

    /// <summary>The switch goes back where it was, with why.</summary>
    private void Undo(bool value, Exception e, string problem)
    {
        LogService.Warn("Clinical image noise: the unit could not be turned " + (value ? "on" : "off"), e);
        Problem = problem;
        _applying = true;
        IsMeasured = !value;
        _applying = false;
    }

    private FlatTreeDataGridSource<ClinicalNoiseRow> BuildSource()
    {
        var source = new FlatTreeDataGridSource<ClinicalNoiseRow>(Rows);
        source.WithReadOnlyText("Unit", r => r.UnitLabel);
        source.WithReadOnlyText("Protocol", r => r.Protocol);
        source.WithReadOnlyText("Kernel · slice", r => r.ReconText);
        source.WithReadOnlyText("Series", r => r.CountText);
        source.WithReadOnlyText("Last noise (HU)", r => r.LastText);
        source.WithReadOnlyText("Median noise (HU)", r => r.MedianText);
        source.WithReadOnlyText("kVp", r => r.KvpText);
        source.WithReadOnlyText("CTDIvol median (mGy)", r => r.CtdivolText);
        source.Columns.Add(new TemplateColumn<ClinicalNoiseRow>("Trend",
            new FuncDataTemplate<ClinicalNoiseRow>((row, _) => StatusBadgeCell.Create(row?.DriftState, row?.DriftClass)), null!, null,
            new TemplateColumnOptions<ClinicalNoiseRow>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (a, b) => string.Compare(a?.DriftState, b?.DriftState, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (a, b) => string.Compare(b?.DriftState, a?.DriftState, StringComparison.CurrentCultureIgnoreCase),
            }));
        if (source.RowSelection is { } selection)
            selection.SelectionChanged += (_, _) => SelectedRow = selection.SelectedItem;
        return source;
    }
}
