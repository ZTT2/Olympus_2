using System;
using System.Collections.Generic;
using System.Globalization;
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
using Olympus_2.Services;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

/// <summary>An MR protocol of one scanner as the table shows it (B5.19).</summary>
public sealed record MrLibraryRow(string Scanner, MrProtocolStats Stats)
{
    public string Protocol => Stats.Protocol;
}

/// <summary>
/// Dose Monitoring, more views (batch 5): Fluoroscopy by operator (B5.22, names pseudonymised until the toggle), Mammography dose
/// (B5.17, header dose against the Dance estimate) and MR protocols (B5.19, SAR, B1+rms and operating modes from series headers).
/// Each import button reads the folder for the view that is showing.
/// </summary>
public partial class DosimetryViewModel
{
    public const string MonitorOperators = "Fluoroscopy by operator", MonitorMammo = "Mammography dose", MonitorMr = "MR protocols (SAR)";

    public bool IsOperatorMonitoring => MonitoringShow == MonitorOperators;
    public bool IsMammoMonitoring => MonitoringShow == MonitorMammo;
    public bool IsMrMonitoring => MonitoringShow == MonitorMr;

    /// <summary>A view of the more-views panel is showing (it replaces the CT, paediatric and projection tables).</summary>
    public bool IsMoreMonitoring => IsOperatorMonitoring || IsMammoMonitoring || IsMrMonitoring || IsCtMoreMonitoring;

    /// <summary>The import button's words for the view showing.</summary>
    public string ImportButtonText => IsMammoMonitoring ? "Import Mammography Exposures…" : IsMrMonitoring ? "Import MR Series Headers…" : "Import Dose Reports (RDSR)…";

    public string ImportButtonTip => IsMammoMonitoring
        ? "Read the mammography dose reports (RDSR) and image headers in a folder; each exposure goes to the unit with its device serial number"
        : IsMrMonitoring
            ? "Read the SAR, dB/dt and operating mode of the MR series in a folder (headers only); each goes to the scanner with its serial number"
            : "Import every dose report (RDSR) in a folder; each goes to the unit with its device serial number";

    private List<MammoExam> _mammoExams = new();
    private List<MrSeriesRecord> _mrRecords = new();
    private Dictionary<int, BreastUnitInputs> _breastInputs = new();
    private int? _breastShownFor = -1;
    private BreastDoseFactors _breastFactors = BreastDoseFactors.Default;

    // ------------------------------------------------------------------ B5.22 fluoroscopy by operator

    public BulkObservableCollection<DoseOperatorRow> OperatorRows { get; } = new();
    public bool HasOperatorRows => OperatorRows.Count > 0;

    /// <summary>Show the operators' names instead of Operator A, B… (off by default; names are sensitive).</summary>
    [ObservableProperty] private bool _showOperatorNames;

    /// <summary>The cases of a procedure an operator needs before they are compared.</summary>
    [ObservableProperty] private decimal? _operatorMinimumCases = DoseOperators.DefaultMinimumCases;

    partial void OnShowOperatorNamesChanged(bool value) => ApplyMonitoring();

    partial void OnOperatorMinimumCasesChanged(decimal? value) => ApplyMonitoring();

    private FlatTreeDataGridSource<DoseOperatorRow>? _operatorSource;
    public FlatTreeDataGridSource<DoseOperatorRow> OperatorSource => _operatorSource ??= BuildOperatorSource();

    private FlatTreeDataGridSource<DoseOperatorRow> BuildOperatorSource()
    {
        var source = new FlatTreeDataGridSource<DoseOperatorRow>(OperatorRows);
        source.WithReadOnlyText("Procedure", r => r.Procedure);
        source.WithReadOnlyText("Operator", r => r.Operator);
        source.WithReadOnlyText("Cases", r => r.CasesText);
        source.WithReadOnlyText("KAP median / 75th (Gy·cm²)", r => r.KapText);
        source.WithReadOnlyText("Ka,r median / highest (mGy)", r => r.KarText);
        source.Columns.Add(new TemplateColumn<DoseOperatorRow>("Ka,r against the procedure median",
            new FuncDataTemplate<DoseOperatorRow>((row, _) => StatusBadgeCell.Create(row?.CompareText, row?.CompareClass)), null!, null,
            new TemplateColumnOptions<DoseOperatorRow> { CanUserResizeColumn = true }));
        return source;
    }

    // ------------------------------------------------------------------ B5.17 mammography dose

    public BulkObservableCollection<BreastExamReview> MammoRows { get; } = new();
    public bool HasMammoRows => MammoRows.Count > 0;

    /// <summary>The header dose and the estimate differ by more than this percentage → flagged.</summary>
    [ObservableProperty] private decimal? _breastThreshold = (decimal)BreastDoseReview.DefaultThresholdPercent;

    partial void OnBreastThresholdChanged(decimal? value) => ApplyMonitoring();

    // The unit's inputs for the estimate (typed or from its last signed test); shown when one unit is picked.
    [ObservableProperty] private decimal? _breastOutput;
    [ObservableProperty] private decimal? _breastOutputKvp;
    [ObservableProperty] private decimal? _breastHvl;
    [ObservableProperty] private string? _breastTargetFilter;
    [ObservableProperty] private decimal? _breastOutputHeight = 4.5m;
    [ObservableProperty] private decimal? _breastKvpExponent = 2;
    [ObservableProperty] private decimal? _breastSid = 66;
    [ObservableProperty] private string _breastInputsSource = string.Empty;
    [ObservableProperty] private string _breastFactorText = string.Empty;
    [ObservableProperty] private string? _breastMessage;

    /// <summary>One unit is picked, so its output and HVL can be edited.</summary>
    public bool CanEditBreastInputs => MonitoringUnit?.Unit?.id is not null && CanEdit;

    public string BreastNote => "The estimate (Dance model: AGD = K × g × c × s, × T for tomosynthesis) uses the unit's measured tube output and HVL " +
                                "and each exposure's mAs, kVp, thickness and target/filter. The 3 mGy limit is a phantom limit for one 2D exposure, not a limit for a patient. " +
                                BreastDoseFactors.Source;

    private FlatTreeDataGridSource<BreastExamReview>? _mammoSource;
    public FlatTreeDataGridSource<BreastExamReview> MammoSource => _mammoSource ??= BuildMammoSource();

    private FlatTreeDataGridSource<BreastExamReview> BuildMammoSource()
    {
        var source = new FlatTreeDataGridSource<BreastExamReview>(MammoRows);
        source.WithReadOnlyText("Date", r => r.DateText);
        source.WithReadOnlyText("View", r => r.ViewText);
        source.WithReadOnlyText("Mode", r => r.Exam.ModeText);
        source.WithReadOnlyText("Thickness (mm)", r => r.ThicknessText);
        source.WithReadOnlyText("kVp", r => r.KvpText);
        source.WithReadOnlyText("Target/filter", r => r.Exam.TargetFilterText);
        source.WithReadOnlyText("Header AGD (mGy)", r => r.HeaderText);
        source.WithReadOnlyText("Dance estimate (mGy)", r => r.EstimateText);
        source.WithReadOnlyText("Difference", r => r.DifferenceText);
        source.WithReadOnlyText("ESAK (mGy)", r => r.EsakText);
        source.Columns.Add(new TemplateColumn<BreastExamReview>("Check",
            new FuncDataTemplate<BreastExamReview>((row, _) => StatusBadgeCell.Create(row?.FlagText, row?.FlagClass)), null!, null,
            new TemplateColumnOptions<BreastExamReview> { CanUserResizeColumn = true }));
        return source;
    }

    private void ShowBreastInputs()
    {
        var unitId = MonitoringUnit?.Unit?.id;
        OnPropertyChanged(nameof(CanEditBreastInputs));
        if (unitId is not { } id) return;
        var i = _breastInputs.GetValueOrDefault(id) ?? new BreastUnitInputs();
        BreastOutput = (decimal?)i.OutputMgyPerMas;
        BreastOutputKvp = (decimal?)i.OutputKvp;
        BreastHvl = (decimal?)i.HvlMm;
        BreastTargetFilter = i.TargetFilter;
        BreastOutputHeight = (decimal)i.OutputHeightCm;
        BreastKvpExponent = (decimal)i.KvpExponent;
        BreastSid = (decimal)i.DefaultSidCm;
        BreastInputsSource = i.Source is { } s ? $"Output from: {s}" : i.OutputMgyPerMas is null ? "No signed test measured a tube output: type it." : "Typed.";
        BreastFactorText = _breastFactors.ToText();
    }

    /// <summary>Save Inputs: keeps the picked unit's output, HVL and geometry for the estimate.</summary>
    [RelayCommand]
    private void SaveBreastInputs()
    {
        if (MonitoringUnit?.Unit?.id is not { } id || !CanEdit) return;
        var inputs = new BreastUnitInputs
        {
            OutputMgyPerMas = (double?)BreastOutput is > 0 and var o ? o : null, OutputKvp = (double?)BreastOutputKvp is > 0 and var k ? k : null,
            HvlMm = (double?)BreastHvl is > 0 and var h ? h : null, OutputHeightCm = (double?)BreastOutputHeight is > 0 and var oh ? oh : 4.5,
            KvpExponent = (double?)BreastKvpExponent is > 0 and var x ? x : 2, DefaultSidCm = (double?)BreastSid is > 0 and var s ? s : 66,
            TargetFilter = string.IsNullOrWhiteSpace(BreastTargetFilter) ? null : BreastTargetFilter.Trim(),
            Source = BreastOutput is not null && _breastInputs.GetValueOrDefault(id)?.OutputMgyPerMas == (double?)BreastOutput ? _breastInputs[id].Source : null
        };
        BreastMessage = TryNow(() => BreastUnitInputs.Save(id, inputs), "The unit's inputs could not be saved.") ?? "Saved.";
        _breastInputs[id] = inputs;
        ApplyMonitoring();
    }

    /// <summary>Save Tables: keeps the edited factor tables when they read; blank brings the built-in ones back.</summary>
    [RelayCommand]
    private void SaveBreastFactors()
    {
        if (!CanEdit) return;
        var text = BreastFactorText;
        if (!string.IsNullOrWhiteSpace(text) && BreastDoseFactors.Parse(text, out var problem) is null)
        {
            BreastMessage = problem;
            return;
        }

        BreastMessage = TryNow(() => BreastDoseFactors.Save(text), "The tables could not be saved.") ?? "Tables saved.";
        _breastFactors = BreastDoseFactors.Read();
        BreastFactorText = _breastFactors.ToText();
        ApplyMonitoring();
    }

    /// <summary>Built-in Tables: clears the practice's tables.</summary>
    [RelayCommand]
    private void ResetBreastFactors()
    {
        BreastFactorText = string.Empty;
        SaveBreastFactors();
    }

    private static string? TryNow(Action action, string failure)
    {
        try
        {
            action();
            return null;
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return failure;
        }
        catch (InvalidOperationException)
        {
            return failure;   // ClientAccess refuses a client account
        }
    }

    // ------------------------------------------------------------------ B5.19 MR protocols

    public BulkObservableCollection<MrLibraryRow> MrRows { get; } = new();
    public bool HasMrRows => MrRows.Count > 0;

    public string MrNote => "SAR, dB/dt and operating mode come from the scanner's own header: the vendor's estimate for a standard patient, not a measurement. " +
                            "B1+rms is usually absent; name its tag in Settings if your scanner writes it. The MR Conditional implant check uses the highest value seen for a protocol.";

    private FlatTreeDataGridSource<MrLibraryRow>? _mrSource;
    public FlatTreeDataGridSource<MrLibraryRow> MrSource => _mrSource ??= BuildMrSource();

    private FlatTreeDataGridSource<MrLibraryRow> BuildMrSource()
    {
        var source = new FlatTreeDataGridSource<MrLibraryRow>(MrRows);
        source.WithReadOnlyText("Scanner", r => r.Scanner);
        source.WithReadOnlyText("Protocol", r => r.Protocol);
        source.WithReadOnlyText("Series", r => r.Stats.SeriesText);
        source.WithReadOnlyText("Whole-body SAR median / 95th / highest (W/kg)", r => r.Stats.SarText);
        source.WithReadOnlyText("B1+rms median / highest (µT)", r => r.Stats.B1rmsText);
        source.WithReadOnlyText("dB/dt highest (T/s)", r => r.Stats.DbdtText);
        source.WithReadOnlyText("RF mode", r => r.Stats.ModeText);
        source.WithReadOnlyText("Gradient mode", r => r.Stats.DbdtModeText);
        return source;
    }

    // ------------------------------------------------------------------ applying the views

    private bool InMonitoringScope(int unitId) =>
        MonitoringUnit?.Unit?.id is { } picked ? unitId == picked : GroupChip.Keep(Filters.Query, _units.GetValueOrDefault(unitId)?.SiteID);

    /// <summary>Fills the tables of the three views from the loaded records; returns the summary of the one showing (empty for the older views).</summary>
    private string ApplyMore(IReadOnlyList<DoseMonitoringStudy> unitStudies)
    {
        var minimum = (int)Math.Max(1, OperatorMinimumCases ?? DoseOperators.DefaultMinimumCases);
        var pseudonyms = ShowOperatorNames ? null : OperatorPseudonymBook.Load();
        OperatorRows.ReplaceAll(DoseOperators.ByProcedureAndOperator(unitStudies, minimum, ShowOperatorNames, pseudonyms));
        pseudonyms?.Save();
        var exams = _mammoExams.Where(e => InMonitoringScope(e.UnitId)).ToList();
        MammoRows.ReplaceAll(BreastDoseReview.Review(exams, id => _breastInputs.GetValueOrDefault(id) ?? new BreastUnitInputs(), _breastFactors,
            (double)(BreastThreshold ?? (decimal)BreastDoseReview.DefaultThresholdPercent)));
        MrRows.ReplaceAll(MrProtocolLibrary.Stats(_mrRecords.Where(r => InMonitoringScope(r.UnitId)))
            .Select(s => new MrLibraryRow(_units.TryGetValue(s.UnitId, out var u) ? UnitLabel(u) : "Unit", s)));
        var pickedUnit = MonitoringUnit?.Unit?.id;
        if (pickedUnit != _breastShownFor)
        {
            _breastShownFor = pickedUnit;
            ShowBreastInputs();
        }

        foreach (var name in new[] { nameof(HasOperatorRows), nameof(HasMammoRows), nameof(HasMrRows), nameof(HasShownMonitoringRows) })
            OnPropertyChanged(name);
        var ctMore = ApplyCtMore(unitStudies);   // G4: typical values, lung screening, scan length, centering, organ doses
        if (!_monitoringLoaded) return string.Empty;
        if (IsCtMoreMonitoring) return ctMore;
        if (IsOperatorMonitoring)
        {
            var named = unitStudies.Where(s => s.Kind != DoseMonitoringStats.KindCt && DoseOperators.Key(s.OperatorName).Length > 0).ToList();
            var total = unitStudies.Count(s => s.Kind != DoseMonitoringStats.KindCt);
            return total == 0 ? "No X-ray or fluoroscopy studies imported"
                : named.Count == 0 ? $"{total.Plural("study", "studies")} · none names an operator"
                : $"{total.Plural("study", "studies")} · {named.Count} name an operator · {named.Select(s => DoseOperators.Key(s.OperatorName)).Distinct().Count().Plural("operator")}";
        }

        if (IsMammoMonitoring)
        {
            var flagged = MammoRows.Count(r => r.Differs || r.Outlier);
            return MammoRows.Count == 0 ? "No mammography exposures imported"
                : $"{MammoRows.Count.Plural("exposure")} · {MammoRows.Count(r => r.Estimate is not null)} with an estimate" + (flagged > 0 ? $" · {flagged} flagged" : string.Empty);
        }

        return MrRows.Count == 0 ? "No MR series imported" : $"{MrRows.Sum(r => r.Stats.Series).Plural("series", "series")} · {MrRows.Count.Plural("protocol")}";
    }

    // ------------------------------------------------------------------ the imports

    private async Task ImportMammoAsync(string path)
    {
        if (!CanImportDoseReports) return;
        IsImporting = true;
        ImportResult = "Reading the mammography files…";
        try
        {
            var units = _units.Values.ToList();
            var chosen = MonitoringUnit?.Unit;
            var by = GlobalConfig.currentUser?.DisplayName;
            MammoImportPlan? plan = null;
            var failure = await AttemptAsync(async () =>
            {
                plan = await Task.Run(() => MammoExams.Import(MammoRdsr.ReadAll(path), units, chosen, by));
            }, "The mammography files could not be imported.");
            ImportResult = failure ?? plan!.Summary;
            if (failure is null && plan!.ToAdd.Count > 0)
            {
                NotifyUser("Dose Monitoring", plan.ToAdd.Count.Plural("mammography exposure") + " imported");
                LoadMonitoring();
            }
        }
        finally
        {
            IsImporting = false;
        }
    }

    private async Task ImportMrAsync(string path)
    {
        if (!CanImportDoseReports) return;
        IsImporting = true;
        ImportResult = "Reading the MR headers…";
        try
        {
            var units = _units.Values.ToList();
            var chosen = MonitoringUnit?.Unit;
            var by = GlobalConfig.currentUser?.DisplayName;
            MrImportPlan? plan = null;
            var failure = await AttemptAsync(async () =>
            {
                plan = await Task.Run(() =>
                {
                    var sources = MrSafetyReader.ReadAll(path, AppSettings.Get(MrProtocolLibrary.B1TagSetting), out var without);
                    return MrProtocolLibrary.Import(sources, without, units, chosen, by);
                });
            }, "The MR headers could not be imported.");
            ImportResult = failure ?? plan!.Summary;
            if (failure is null && plan!.ToAdd.Count > 0)
            {
                NotifyUser("Dose Monitoring", plan.ToAdd.Count.Plural("MR series", "MR series") + " imported");
                LoadMonitoring();
            }
        }
        finally
        {
            IsImporting = false;
        }
    }

    // ------------------------------------------------------------------ CSV of the view showing

    private bool CanExportMore => IsCtMoreMonitoring ? CanExportCtMore : IsOperatorMonitoring ? HasOperatorRows : IsMammoMonitoring ? HasMammoRows : IsMrMonitoring && HasMrRows;

    /// <summary>The CSV of the more-views table showing.</summary>
    public string MoreCsv() => IsCtMoreMonitoring ? CtMoreCsv() : IsOperatorMonitoring ? CsvWriter.Build(DoseOperators.CsvHeaders, DoseOperators.CsvRows(OperatorRows))
        : IsMammoMonitoring ? CsvWriter.Build(BreastDoseReview.CsvHeaders, BreastDoseReview.CsvRows(MammoRows))
        : CsvWriter.Build(MrProtocolLibrary.CsvHeaders, MrProtocolLibrary.CsvRows(MrRows.Select(r => r.Stats)));

    [RelayCommand]
    private async Task ExportMoreCsv(Control? anchor)
    {
        if (!CanExportMore) return;
        var kind = IsCtMoreMonitoring ? CtMoreCsvKind : IsOperatorMonitoring ? "fluoro_operators" : IsMammoMonitoring ? "mammography_dose" : "mr_protocols";
        var name = GlobalConfig.SafeFileName(MonitoringUnit?.Unit is { } u ? UnitLabel(u) : ScopeLabel, "Site");
        await TryAsync("Dose Monitoring", async () =>
        {
            var csv = MoreCsv();
            var saved = await ExportService.SaveAsync(anchor, "Export the table", $"{name}_{kind}.csv", ExportService.CsvFile,
                () => Task.Run(() => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray()));
            if (saved is not null) NotifyUser("Dose Monitoring", $"Saved {saved}");
        }, failure: "Could not export the table.");
    }
}
