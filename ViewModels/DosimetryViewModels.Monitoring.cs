using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

/// <summary>A choice of the Dose Monitoring unit drop-down: one unit of the site, or every unit (Unit null).</summary>
public sealed record DoseMonitoringUnitOption(Units? Unit, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The Dosimetry page's Dose Monitoring view (View switch: Levels · Timeline · Monitoring): studies imported from the units'
/// dose reports (RDSR) by protocol, with count, median and 75th percentile CTDIvol and DLP against the built-in DRLs and the CT
/// notification levels; Import Dose Reports (RDSR)… and Export CSV….
/// </summary>
public partial class DosimetryViewModel
{
    public const string MonitoringLoad = "the dose monitoring studies";

    public BulkObservableCollection<DoseMonitoringUnitOption> MonitoringUnits { get; } = new();

    [ObservableProperty] private DoseMonitoringUnitOption? _monitoringUnit;

    /// <summary>The rows of the Dose Monitoring table: one per protocol.</summary>
    public BulkObservableCollection<DoseProtocolStats> MonitoringRows { get; } = new();

    private FlatTreeDataGridSource<DoseProtocolStats>? _monitoringSource;

    public FlatTreeDataGridSource<DoseProtocolStats> MonitoringSource => _monitoringSource ??= BuildMonitoringSource();

    /// <summary>"42 studies · 5 protocols · 2 medians above a DRL", or what is missing.</summary>
    [ObservableProperty] private string _monitoringSummary = string.Empty;

    /// <summary>What the last import did ("12 studies imported. 3 already imported."); empty before one.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasImportResult))]
    private string? _importResult;

    public bool HasImportResult => !string.IsNullOrWhiteSpace(ImportResult);

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ImportDoseReportsCommand))]
    private bool _isImporting;

    public bool HasNoMonitoringStudies => ShowMonitoring && _monitoringLoaded && _monitoringStudies.Count == 0;

    public bool HasMonitoringRows => MonitoringRows.Count > 0;

    public string DrlSource => DoseReferenceLevels.Source;

    private List<DoseMonitoringStudy> _monitoringStudies = new();
    private bool _monitoringLoaded;

    partial void OnMonitoringUnitChanged(DoseMonitoringUnitOption? value) => ApplyMonitoring();

    /// <summary>The site's units as the drop-down's choices (All units first), keeping the unit chosen when it is still there.</summary>
    private void FillMonitoringUnits()
    {
        var keep = MonitoringUnit?.Unit?.id;
        var options = new List<DoseMonitoringUnitOption> { new(null, "All units") };
        options.AddRange(_units.Values.OrderBy(UnitLabel, StringComparer.CurrentCultureIgnoreCase).Select(u => new DoseMonitoringUnitOption(u, UnitLabel(u))));
        MonitoringUnits.ReplaceAll(options);
        MonitoringUnit = MonitoringUnits.FirstOrDefault(o => keep is not null && o.Unit?.id == keep) ?? MonitoringUnits[0];
    }

    private static string UnitLabel(Units u) => ExportService.UnitLabel(u);

    /// <summary>Reads the site's dose monitoring studies (when the view is shown).</summary>
    private void LoadMonitoring()
    {
        if (!IsMonitoring || !_reportsLoaded)
        {
            Loading.Forget(MonitoringLoad);
            return;
        }
        var unitIds = _units.Keys.ToList();
        _ = Loading.Run(MonitoringLoad, () => (DoseMonitoringStudies.ForUnits(unitIds), MammoExams.ForUnits(unitIds), MrProtocolLibrary.ForUnits(unitIds),
            BreastDoseFactors.Read(), ReadBreastInputs(unitIds)), loaded =>
        {
            var (studies, mammo, mr, factors, inputs) = loaded;
            _mammoExams = mammo;
            _mrRecords = mr;
            _breastFactors = factors;
            _breastInputs = inputs;
            _breastShownFor = -1;
            _monitoringStudies = studies;
            _monitoringLoaded = true;
            ApplyMonitoring();
            LoadDisplayErrors(studies);   // DOS.17
            LoadCtMore(unitIds);   // G4
            LoadDisplayFactorMap();   // B3.07
        });
    }

    /// <summary>Forgets the studies of another site (called when the site changes).</summary>
    private void ResetMonitoring()
    {
        _monitoringStudies = new List<DoseMonitoringStudy>();
        _monitoringLoaded = false;
        _mammoExams = new List<MammoExam>();
        _mrRecords = new List<MrSeriesRecord>();
        ResetCtMore();
        OperatorRows.Clear();
        MammoRows.Clear();
        MrRows.Clear();
        MonitoringRows.Clear();
        MonitoringSummary = string.Empty;
        MonitoringCorrection = string.Empty;
        _displayErrors = new Dictionary<int, MeasuredUnitValue>();
        _displayFactorMap = new Dictionary<(int, string), DisplayFactor>();
        DisplayFactorText = string.Empty;
        ImportResult = null;
        OnPropertyChanged(nameof(HasNoMonitoringStudies));
        OnPropertyChanged(nameof(HasMonitoringRows));
    }

    private void ApplyMonitoring()
    {
        var unitId = MonitoringUnit?.Unit?.id;
        var query = Filters.Query;
        var unitStudies = _monitoringStudies.Where(s => unitId is null ? GroupChip.Keep(query, _units.GetValueOrDefault(s.UnitId)?.SiteID) : s.UnitId == unitId).ToList();
        var studies = unitStudies.Where(s => s.Kind == DoseMonitoringStats.KindCt).ToList();
        var ctLevels = ScopeLevels(DoseReport.Ct) is { Count: > 0 } l ? l : null;
        var keepTrend = TrendProtocol?.Protocol;
        MonitoringRows.ReplaceAll(DoseMonitoringStats.ByProtocol(studies, ctLevels));
        TrendProtocol = MonitoringRows.FirstOrDefault(r => keepTrend is not null && r.Protocol == keepTrend);
        var above = MonitoringRows.Count(r => r.State == DrlState.Above);
        var extras = ApplyMonitoringExtras(unitStudies);
        UpdateMonitoringCorrection();
        MonitoringSummary = !_monitoringLoaded ? string.Empty
            : !IsCtMonitoring ? extras
            : studies.Count == 0 ? (unitId is null ? (IsAllSites ? "No CT studies imported yet" : "No CT studies imported for this site") : "No CT studies imported for this unit")
            : $"{studies.Count.Plural("study", "studies")} · {MonitoringRows.Count.Plural("protocol")}" +
              (above > 0 ? $" · {above.Plural("median")} above a DRL" : string.Empty);
        OnPropertyChanged(nameof(HasNoMonitoringStudies));
        OnPropertyChanged(nameof(HasMonitoringRows));
        OnPropertyChanged(nameof(HasShownMonitoringRows));
        ExportMonitoringCsvCommand.NotifyCanExecuteChanged();
    }

    private bool CanImportDoseReports => CanEdit && _reportsLoaded && !IsImporting;

    /// <summary>The inputs of the estimate for the units that have mammography exposures (the last signed test's output where none is saved).</summary>
    private static Dictionary<int, BreastUnitInputs> ReadBreastInputs(IReadOnlyList<int> unitIds)
    {
        var withExams = MammoExams.ForUnits(unitIds).Select(e => e.UnitId).Distinct().ToHashSet();
        return unitIds.Distinct().ToDictionary(id => id, id => withExams.Contains(id) ? BreastUnitInputs.ReadWithTestOutput(id) : BreastUnitInputs.Read(id));
    }

    /// <summary>Import Dose Reports (RDSR)…: asks for a folder of dose reports and imports them.</summary>
    [RelayCommand(CanExecute = nameof(CanImportDoseReports))]
    private async Task ImportDoseReports(Control? anchor)
    {
        if (anchor is null || !CanImportDoseReports) return;
        var title = IsMammoMonitoring ? "Import mammography dose reports and images from a folder"
            : IsMrMonitoring ? "Import MR series from a folder" : "Import dose reports (RDSR) from a folder";
        if (await Views.PageViewHelpers.OpenFolderAsync(anchor, title) is not { } path) return;
        if (IsMammoMonitoring) await ImportMammoAsync(path);
        else if (IsMrMonitoring) await ImportMrAsync(path);
        else await ImportDoseReportsAsync(path);
    }

    /// <summary>
    /// Reads the dose reports in <paramref name="path"/> off the UI thread and stores their studies: each goes to the scope's unit
    /// whose serial number matches the report's device serial number, else to the unit chosen in the drop-down; a study
    /// already imported is skipped. Shows what was done in <see cref="ImportResult"/>.
    /// </summary>
    public async Task ImportDoseReportsAsync(string path)
    {
        if (!CanImportDoseReports) return;
        IsImporting = true;
        ImportResult = "Reading the dose reports…";
        try
        {
            var units = _units.Values.ToList();
            var chosen = MonitoringUnit?.Unit;
            var by = GlobalConfig.currentUser?.DisplayName;
            DoseMonitoringImportPlan? plan = null;
            var others = 0;
            var failure = await AttemptAsync(async () =>
            {
                (plan, others) = await Task.Run(() =>
                {
                    var reports = RdsrReader.ReadAll(path, out var notReports);
                    return (DoseMonitoringStudies.Import(reports, units, chosen, by), notReports);
                });
            }, "The dose reports could not be imported.");
            ImportResult = failure ?? plan!.Summary(others);
            if (failure is null && plan!.ToAdd.Count > 0)
            {
                NotifyUser("Dose Monitoring", plan.ToAdd.Count.Plural("study", "studies") + " imported");
                IsMonitoring = true;
                LoadMonitoring();
            }
        }
        finally
        {
            IsImporting = false;
        }
    }

    private bool CanExportMonitoringCsv => MonitoringRows.Count > 0;

    /// <summary>Export CSV…: the Dose Monitoring table as shown (unit filter applied) with the DRL source line.</summary>
    [RelayCommand(CanExecute = nameof(CanExportMonitoringCsv))]
    private async Task ExportMonitoringCsv(Control? anchor)
    {
        var rows = MonitoringRows.ToList();
        var name = GlobalConfig.SafeFileName(MonitoringUnit?.Unit is { } u ? UnitLabel(u) : ScopeLabel, "Site");
        await TryAsync("Dose Monitoring", async () =>
        {
            var saved = await ExportService.SaveAsync(anchor, "Export dose monitoring", $"{name}_dose_monitoring.csv", ExportService.CsvFile,
                () => Task.Run(() => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(MonitoringCsv(rows))).ToArray()));
            if (saved is not null) NotifyUser("Dose Monitoring", $"Saved {saved}");
        }, failure: "Could not export the table.");
    }

    /// <summary>The CSV text of the Dose Monitoring rows.</summary>
    public static string MonitoringCsv(IEnumerable<DoseProtocolStats> rows) =>
        CsvWriter.Build(DoseMonitoringStats.CsvHeaders, DoseMonitoringStats.CsvRows(rows));

    private FlatTreeDataGridSource<DoseProtocolStats> BuildMonitoringSource()
    {
        var source = new FlatTreeDataGridSource<DoseProtocolStats>(MonitoringRows);
        source.WithReadOnlyText("Protocol", r => r.Protocol);
        source.WithReadOnlyText("Region", r => r.RegionText);
        source.WithReadOnlyText("Studies", r => r.CountText);
        source.WithReadOnlyText("CTDIvol median / 75th (mGy)", r => r.CtdivolText);
        source.WithReadOnlyText("DLP median / 75th (mGy·cm)", r => r.DlpText);
        source.WithReadOnlyText("SSDE median (mGy)", r => r.SsdeText);
        source.WithReadOnlyText("DRL", r => r.DrlText);
        source.Columns.Add(new TemplateColumn<DoseProtocolStats>("Compared with DRL",
            new FuncDataTemplate<DoseProtocolStats>((row, _) => StatusBadgeCell.Create(row?.StateText, row?.StateClass)), null!, null,
            new TemplateColumnOptions<DoseProtocolStats>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(left?.StateText, right?.StateText, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.StateText, left?.StateText, StringComparison.CurrentCultureIgnoreCase)
            }));
        source.WithReadOnlyText("At a notification level", r => r.AboveNotificationText);
        // DOS.04: picking a protocol shows its monthly trend under the table.
        if (source.RowSelection is { } selection)
            selection.SelectionChanged += (_, _) => TrendProtocol = selection.SelectedItem;
        return source;
    }
}
