using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

namespace Olympus_2.ViewModels;

/// <summary>One CT exam with its estimated organ doses (B5.18).</summary>
public sealed record OrganExamRow(DoseMonitoringStudy Study, string RangeText, double LengthCm, string DosesText, bool Placeholder)
{
    public string DateText => Study.StudyDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "—";
    public string ProtocolText => Study.Protocol ?? "(no protocol)";
    public string CtdivolText => DoseMonitoringStats.Format(Study.CtdivolMgy);
    public string LengthText => DoseMonitoringStats.Format(LengthCm);
}

/// <summary>
/// Dose Monitoring, CT patient dose views (batch 5, group G4): Typical values and DRLs (B5.15), Lung screening dose (B5.16), Scan length (B5.20),
/// Patient centering (B5.21) and Organ doses (B5.18, estimate per exam). They use the CT studies already imported (the RDSR import button) except
/// Patient centering, which is filled by the DICOM listener for the units switched on there.
/// </summary>
public partial class DosimetryViewModel
{
    public const string MonitorTypical = "Typical values and local DRLs", MonitorLung = "Lung screening dose", MonitorScanLength = "Scan length outliers",
        MonitorCentering = "Patient centering", MonitorOrgan = "Organ doses (estimate)";

    public bool IsTypicalMonitoring => MonitoringShow == MonitorTypical;
    public bool IsLungMonitoring => MonitoringShow == MonitorLung;
    public bool IsScanLengthMonitoring => MonitoringShow == MonitorScanLength;
    public bool IsCenteringMonitoring => MonitoringShow == MonitorCentering;
    public bool IsOrganMonitoring => MonitoringShow == MonitorOrgan;

    /// <summary>One of the CT patient dose views is showing (<see cref="DoseMonitoringCtView"/>).</summary>
    public bool IsCtMoreMonitoring => IsTypicalMonitoring || IsLungMonitoring || IsScanLengthMonitoring || IsCenteringMonitoring || IsOrganMonitoring;

    /// <summary>One of the wave 1 views (operators, mammography, MR) is showing.</summary>
    public bool IsDataMoreMonitoring => IsOperatorMonitoring || IsMammoMonitoring || IsMrMonitoring;

    /// <summary>The empty-table hint: what to do to fill the view showing.</summary>
    public string MonitoringEmptyHint => IsCenteringMonitoring
        ? "Turn on Audit this unit, then let the scanner send its CT series to the DICOM listener (Settings › DICOM Listener); only numbers are kept"
        : "Import a folder of the units' dose reports (RDSR) to compare each protocol with the DRLs";

    private bool _loadingCtSettings;

    /// <summary>A setting of one of these views changed: show it, unless the settings are being read (then the apply follows once).</summary>
    private void ApplyCt()
    {
        if (!_loadingCtSettings) ApplyMonitoring();
    }

    // ------------------------------------------------------------------ B5.15 typical values and local DRLs

    public BulkObservableCollection<TypicalValueRow> TypicalRows { get; } = new();
    public bool HasTypicalRows => TypicalRows.Count > 0;

    [ObservableProperty] private decimal? _typicalMinimumExams = TypicalValueSettings.DefaultMinimumExams;
    [ObservableProperty] private decimal? _typicalMinimumEntities = TypicalValueSettings.DefaultMinimumEntities;
    [ObservableProperty] private string _typicalEdgesText = TypicalValueSettings.DefaultEdges;

    /// <summary>Count sites, not scanners, as the entities whose typical values a local DRL is taken over.</summary>
    [ObservableProperty] private bool _typicalBySite;

    /// <summary>Show a row for each scanner (or site) under each protocol.</summary>
    [ObservableProperty] private bool _typicalShowEntities;

    [ObservableProperty] private string _drlSetName = string.Empty;
    [ObservableProperty] private DoseDrlSet? _selectedDrlSet;
    [ObservableProperty] private string? _typicalMessage;

    public BulkObservableCollection<DoseDrlSet> DrlSets { get; } = new();
    public bool HasDrlSets => DrlSets.Count > 0;

    partial void OnTypicalMinimumExamsChanged(decimal? value) => ApplyCt();
    partial void OnTypicalMinimumEntitiesChanged(decimal? value) => ApplyCt();
    partial void OnTypicalBySiteChanged(bool value) => ApplyCt();
    partial void OnTypicalShowEntitiesChanged(bool value) => ApplyCt();

    public string TypicalNote => DoseTypicalValues.Source;

    private TypicalValueSettings TypicalSettings => new((int)Math.Max(1, TypicalMinimumExams ?? 1), (int)Math.Max(1, TypicalMinimumEntities ?? 1),
        TypicalValueSettings.ParseEdges(TypicalEdgesText) is { Count: > 0 } e ? e : TypicalValueSettings.ParseEdges(TypicalValueSettings.DefaultEdges));

    private FlatTreeDataGridSource<TypicalValueRow>? _typicalSource;
    public FlatTreeDataGridSource<TypicalValueRow> TypicalSource => _typicalSource ??= BuildTypicalSource();

    private FlatTreeDataGridSource<TypicalValueRow> BuildTypicalSource()
    {
        var source = new FlatTreeDataGridSource<TypicalValueRow>(TypicalRows);
        source.WithReadOnlyText("Protocol", r => r.ProtocolText);
        source.WithReadOnlyText("Size band", r => r.BandText);
        source.WithReadOnlyText("Scanner or site", r => r.Entity);
        source.WithReadOnlyText("With enough exams", r => r.ScannersText);
        source.WithReadOnlyText("Exams", r => r.ExamsText);
        source.WithReadOnlyText("Typical value CTDIvol · DLP (mGy · mGy·cm)", r => r.TypicalText);
        source.WithReadOnlyText("Local DRL CTDIvol · DLP", r => r.LocalDrlText);
        source.WithReadOnlyText("Achievable dose CTDIvol · DLP", r => r.AchievableText);
        source.WithReadOnlyText("National DRL CTDIvol · DLP", r => r.NationalText);
        source.Columns.Add(new TemplateColumn<TypicalValueRow>("Label",
            new FuncDataTemplate<TypicalValueRow>((row, _) => StatusBadgeCell.Create(row?.LabelText, row?.LabelClass)), null!, null,
            new TemplateColumnOptions<TypicalValueRow> { CanUserResizeColumn = true }));
        return source;
    }

    private string? EntityName(DoseMonitoringStudy s) => !_units.TryGetValue(s.UnitId, out var unit) ? null
        : TypicalBySite ? Sites.FirstOrDefault(x => x.SiteID == unit.SiteID)?.Name : UnitLabel(unit);

    private string ScannerOf(int unitId) => _units.TryGetValue(unitId, out var u) ? UnitLabel(u) : "Unit";

    private string ScopeName => MonitoringUnit?.Unit is { } u ? UnitLabel(u) : ScopeLabel;

    [RelayCommand]
    private void SaveTypicalSettings()
    {
        if (!CanEdit) return;
        TypicalMessage = TryNow(() => TypicalValueSettings.Save((int?)TypicalMinimumExams, (int?)TypicalMinimumEntities, TypicalEdgesText), "The settings could not be saved.") ?? "Settings saved.";
        ApplyMonitoring();
    }

    /// <summary>Save Practice DRL Set: keeps today's summary rows, with the settings and scope, as a dated set.</summary>
    [RelayCommand]
    private void SaveDrlSet()
    {
        if (!CanEdit || !TypicalRows.Any(r => r.IsSummary)) return;
        var s = TypicalSettings;
        var parameters = $"at least {s.MinimumExams} exams per {(TypicalBySite ? "site" : "scanner")}, at least {s.MinimumEntities} {(TypicalBySite ? "sites" : "scanners")} for a local DRL, weight bands {s.EdgeText} kg";
        var by = GlobalConfig.currentUser?.DisplayName;
        TypicalMessage = TryNow(() => DoseDrlSets.Save(DrlSetName, ScopeName, TypicalBySite ? "site" : "scanner", parameters, TypicalRows, by), "The set could not be saved.") ?? "Practice DRL set saved.";
        DrlSetName = string.Empty;
        ReloadDrlSets();
    }

    [RelayCommand]
    private void DeleteDrlSet()
    {
        if (!CanEdit || SelectedDrlSet?.Id is not { } id) return;
        TypicalMessage = TryNow(() => DoseDrlSets.Delete(id), "The set could not be deleted.") ?? "Set deleted.";
        ReloadDrlSets();
    }

    private void ReloadDrlSets()
    {
        try
        {
            DrlSets.ReplaceAll(DoseDrlSets.All());
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            DrlSets.ReplaceAll(Array.Empty<DoseDrlSet>());
        }

        SelectedDrlSet = DrlSets.FirstOrDefault();
        OnPropertyChanged(nameof(HasDrlSets));
    }

    [RelayCommand]
    private async System.Threading.Tasks.Task ExportDrlSet(Control? anchor)
    {
        if (SelectedDrlSet is not { } set) return;
        await TryAsync("Dose Monitoring", async () =>
        {
            var csv = CsvWriter.Build(DoseTypicalValues.CsvHeaders, DoseDrlSets.CsvRows(set));
            var saved = await ExportService.SaveAsync(anchor, "Export the practice DRL set", $"{GlobalConfig.SafeFileName(set.Name, "DRL set")}.csv", ExportService.CsvFile,
                () => System.Threading.Tasks.Task.Run(() => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray()));
            if (saved is not null) NotifyUser("Dose Monitoring", $"Saved {saved}");
        }, failure: "Could not export the set.");
    }

    // ------------------------------------------------------------------ B5.16 lung screening dose

    public BulkObservableCollection<LungScreeningRow> LungRows { get; } = new();
    public BulkObservableCollection<LungScreeningExam> LungAboveExams { get; } = new();
    public bool HasLungRows => LungRows.Count > 0;
    public bool HasLungAbove => LungAboveExams.Count > 0;

    [ObservableProperty] private string _lungKeywords = LungScreeningSettings.DefaultKeywords;
    [ObservableProperty] private decimal? _lungLimit = (decimal)LungScreeningSettings.DefaultLimitMgy;
    [ObservableProperty] private decimal? _lungStandardDiameter = (decimal)LungScreeningSettings.DefaultStandardDiameterCm;
    [ObservableProperty] private string? _lungMessage;

    partial void OnLungKeywordsChanged(string value) => ApplyCt();
    partial void OnLungLimitChanged(decimal? value) => ApplyCt();
    partial void OnLungStandardDiameterChanged(decimal? value) => ApplyCt();

    public string LungNote => LungScreeningDose.Note + " " + DoseSsde.Source;

    private LungScreeningSettings LungSettings => new(LungScreeningSettings.Split(LungKeywords) is { Count: > 0 } k ? k : LungScreeningSettings.Split(LungScreeningSettings.DefaultKeywords),
        (double?)LungLimit is > 0 and var l ? l : LungScreeningSettings.DefaultLimitMgy,
        (double?)LungStandardDiameter is >= DoseSsde.MinDiameterCm and <= DoseSsde.MaxDiameterCm and var d ? d : LungScreeningSettings.DefaultStandardDiameterCm);

    [RelayCommand]
    private void SaveLungSettings()
    {
        if (!CanEdit) return;
        LungMessage = TryNow(() => LungScreeningSettings.Save(LungKeywords, (double?)LungLimit, (double?)LungStandardDiameter), "The settings could not be saved.") ?? "Settings saved.";
    }

    private FlatTreeDataGridSource<LungScreeningRow>? _lungSource;
    public FlatTreeDataGridSource<LungScreeningRow> LungSource => _lungSource ??= BuildLungSource();

    private FlatTreeDataGridSource<LungScreeningRow> BuildLungSource()
    {
        var source = new FlatTreeDataGridSource<LungScreeningRow>(LungRows);
        source.WithReadOnlyText("Scanner", r => r.Scanner);
        source.WithReadOnlyText("Exams", r => r.ExamsText);
        source.WithReadOnlyText("With a size (SSDE)", r => r.CoverageText);
        source.WithReadOnlyText("CTDIvol median / 95th (mGy)", r => r.CtdivolText);
        source.Columns.Add(new TemplateColumn<LungScreeningRow>("Compliant",
            new FuncDataTemplate<LungScreeningRow>((row, _) => StatusBadgeCell.Create(row?.CompliantText, row?.StateClass)), null!, null,
            new TemplateColumnOptions<LungScreeningRow> { CanUserResizeColumn = true }));
        source.WithReadOnlyText("Above the limit", r => r.AboveText);
        return source;
    }

    private FlatTreeDataGridSource<LungScreeningExam>? _lungAboveSource;
    public FlatTreeDataGridSource<LungScreeningExam> LungAboveSource => _lungAboveSource ??= BuildLungAboveSource();

    private FlatTreeDataGridSource<LungScreeningExam> BuildLungAboveSource()
    {
        var source = new FlatTreeDataGridSource<LungScreeningExam>(LungAboveExams);
        source.WithReadOnlyText("Date", r => r.DateText);
        source.WithReadOnlyText("Scanner", r => ScannerOf(r.Study.UnitId));
        source.WithReadOnlyText("Protocol", r => r.Study.Protocol ?? "(no protocol)");
        source.WithReadOnlyText("CTDIvol (mGy)", r => r.CtdivolText);
        source.WithReadOnlyText("Effective diameter (cm)", r => r.SizeText);
        source.WithReadOnlyText("Limit for this size (mGy)", r => r.LimitText);
        source.Columns.Add(new TemplateColumn<LungScreeningExam>("Check",
            new FuncDataTemplate<LungScreeningExam>((row, _) => StatusBadgeCell.Create(row?.StatusText, row?.StatusClass)), null!, null,
            new TemplateColumnOptions<LungScreeningExam> { CanUserResizeColumn = true }));
        return source;
    }

    // ------------------------------------------------------------------ B5.20 scan length outliers

    public BulkObservableCollection<ScanLengthRow> ScanLengthRows { get; } = new();
    public BulkObservableCollection<ScanLengthFlag> ScanLengthFlags { get; } = new();
    public bool HasScanLengthRows => ScanLengthRows.Count > 0;
    public bool HasScanLengthFlags => ScanLengthFlags.Count > 0;

    [ObservableProperty] private decimal? _scanLengthPercentile = (decimal)ScanLengthSettings.DefaultPercentile;
    [ObservableProperty] private decimal? _scanLengthMultiple = (decimal)ScanLengthSettings.DefaultMultiple;
    [ObservableProperty] private decimal? _scanLengthMinimum = ScanLengthSettings.DefaultMinimumStudies;
    [ObservableProperty] private string? _scanLengthMessage;

    partial void OnScanLengthPercentileChanged(decimal? value) => ApplyCt();
    partial void OnScanLengthMultipleChanged(decimal? value) => ApplyCt();
    partial void OnScanLengthMinimumChanged(decimal? value) => ApplyCt();

    public string ScanLengthNote => ScanLengthOutliers.Note;

    private ScanLengthSettings ScanLengthSettingsNow => new((double?)ScanLengthPercentile is > 0 and < 100 and var p ? p : null, (double?)ScanLengthMultiple is > 1 and var m ? m : null,
        (int)Math.Max(2, ScanLengthMinimum ?? ScanLengthSettings.DefaultMinimumStudies));

    [RelayCommand]
    private void SaveScanLengthSettings()
    {
        if (!CanEdit) return;
        ScanLengthMessage = TryNow(() => ScanLengthSettings.Save((double?)ScanLengthPercentile, (double?)ScanLengthMultiple, (int?)ScanLengthMinimum), "The settings could not be saved.") ?? "Settings saved.";
    }

    private FlatTreeDataGridSource<ScanLengthRow>? _scanLengthSource;
    public FlatTreeDataGridSource<ScanLengthRow> ScanLengthSource => _scanLengthSource ??= BuildScanLengthSource();

    private FlatTreeDataGridSource<ScanLengthRow> BuildScanLengthSource()
    {
        var source = new FlatTreeDataGridSource<ScanLengthRow>(ScanLengthRows);
        source.WithReadOnlyText("Protocol", r => r.Protocol);
        source.WithReadOnlyText("Studies with a length", r => r.StudiesText);
        source.WithReadOnlyText("Median (cm)", r => r.MedianText);
        source.WithReadOnlyText("5th to 95th percentile (cm)", r => r.SpreadText);
        source.WithReadOnlyText("From", r => r.FromText);
        source.WithReadOnlyText("Flag above (cm)", r => r.ThresholdText);
        source.Columns.Add(new TemplateColumn<ScanLengthRow>("Flagged",
            new FuncDataTemplate<ScanLengthRow>((row, _) => StatusBadgeCell.Create(row?.FlaggedText, row?.StateClass)), null!, null,
            new TemplateColumnOptions<ScanLengthRow> { CanUserResizeColumn = true }));
        return source;
    }

    private FlatTreeDataGridSource<ScanLengthFlag>? _scanLengthFlagSource;
    public FlatTreeDataGridSource<ScanLengthFlag> ScanLengthFlagSource => _scanLengthFlagSource ??= BuildScanLengthFlagSource();

    private FlatTreeDataGridSource<ScanLengthFlag> BuildScanLengthFlagSource()
    {
        var source = new FlatTreeDataGridSource<ScanLengthFlag>(ScanLengthFlags);
        source.WithReadOnlyText("Date", r => r.DateText);
        source.WithReadOnlyText("Scanner", r => ScannerOf(r.Study.UnitId));
        source.WithReadOnlyText("Protocol", r => r.Protocol);
        source.WithReadOnlyText("Scan length (cm)", r => r.LengthText);
        source.WithReadOnlyText("Against the protocol", r => r.RatioText);
        source.WithReadOnlyText("Why", r => r.Why);
        return source;
    }

    // ------------------------------------------------------------------ B5.21 patient centering

    public BulkObservableCollection<CenteringRow> CenteringRows { get; } = new();
    public bool HasCenteringRows => CenteringRows.Count > 0;

    private List<CenteringSeries> _centeringSeries = new();
    private HashSet<int> _centeringUnits = new();

    /// <summary>The picked unit's series are audited as they arrive (opt-in per unit, off by default).</summary>
    [ObservableProperty] private bool _auditPickedUnit;

    [ObservableProperty] private decimal? _centeringLimit = (decimal)CenteringAudit.DefaultLimitMm;
    [ObservableProperty] private string? _centeringMessage;
    private bool _settingAudit;

    /// <summary>A single unit is picked, so the audit can be switched for it.</summary>
    public bool CanSetAudit => MonitoringUnit?.Unit?.id is not null && CanEdit;

    public string CenteringNote => CenteringAudit.Note;

    /// <summary>"The audit is on for 2 units" or that it is off.</summary>
    public string CenteringStateText => _centeringUnits.Count == 0 ? "The audit is off for every unit."
        : $"The audit is on for {_centeringUnits.Count.Plural("unit")}: {string.Join(", ", _centeringUnits.Where(_units.ContainsKey).Select(id => UnitLabel(_units[id])).Take(3))}" + (_centeringUnits.Count > 3 ? "…" : string.Empty);

    partial void OnCenteringLimitChanged(decimal? value) => ApplyCt();

    partial void OnAuditPickedUnitChanged(bool value)
    {
        if (_settingAudit || MonitoringUnit?.Unit?.id is not { } id || !CanEdit) return;
        CenteringMessage = TryNow(() => CenteringAudit.SetEnabled(id, value, GlobalConfig.currentUser?.DisplayName), "The setting could not be saved.")
                           ?? (value ? "This unit's CT series are measured as they arrive at the DICOM listener (Settings › DICOM Listener must be on)." : "The audit is off for this unit.");
        if (value) _centeringUnits.Add(id);
        else _centeringUnits.Remove(id);
        OnPropertyChanged(nameof(CenteringStateText));
    }

    [RelayCommand]
    private void SaveCenteringLimit()
    {
        if (!CanEdit) return;
        CenteringMessage = TryNow(() => CenteringAudit.SaveLimitMm((double?)CenteringLimit), "The limit could not be saved.") ?? "Limit saved.";
    }

    private FlatTreeDataGridSource<CenteringRow>? _centeringSource;
    public FlatTreeDataGridSource<CenteringRow> CenteringSource => _centeringSource ??= BuildCenteringSource();

    private FlatTreeDataGridSource<CenteringRow> BuildCenteringSource()
    {
        var source = new FlatTreeDataGridSource<CenteringRow>(CenteringRows);
        source.WithReadOnlyText("Scanner", r => r.Scanner);
        source.WithReadOnlyText("Protocol", r => r.ProtocolText);
        source.WithReadOnlyText("Series", r => r.SeriesText);
        source.Columns.Add(new TemplateColumn<CenteringRow>("Median vertical offset (mm, + is low)",
            new FuncDataTemplate<CenteringRow>((row, _) => StatusBadgeCell.Create(row?.MedianText, row?.StateClass)), null!, null,
            new TemplateColumnOptions<CenteringRow> { CanUserResizeColumn = true }));
        source.WithReadOnlyText("Spread, SD (mm)", r => r.SpreadText);
        source.WithReadOnlyText("Beyond the limit", r => r.OutsideText);
        source.WithReadOnlyText("Front-to-back size (mm)", r => r.ApText);
        source.WithReadOnlyText("Trend", r => r.TrendText);
        return source;
    }

    // ------------------------------------------------------------------ B5.18 organ doses

    public BulkObservableCollection<OrganExamRow> OrganRows { get; } = new();
    public bool HasOrganRows => OrganRows.Count > 0;

    private OrganDoseTable _organTable = OrganDoseTable.Placeholder;

    [ObservableProperty] private string _organTableText = string.Empty;
    [ObservableProperty] private string? _organMessage;

    public string OrganNote => (_organTable.IsPlaceholder ? CtOrganDose.PlaceholderNote + " " : string.Empty) + CtOrganDose.UncertaintyNote +
                               " The scan is placed on the body from the protocol's name (the table's start lines) and its length (the report's scan length, else DLP ÷ CTDIvol); " +
                               "the most exposed organs for a reference adult are shown. The Physics calculators drawer holds the same calculation with a chosen range. Source: " + _organTable.Source;

    [RelayCommand]
    private void SaveOrganTable()
    {
        if (!CanEdit) return;
        var text = OrganTableText;
        if (!string.IsNullOrWhiteSpace(text) && OrganDoseTable.Parse(text, out var problem) is null)
        {
            OrganMessage = problem;
            return;
        }

        OrganMessage = TryNow(() => OrganDoseTable.Save(text), "The table could not be saved.") ?? "Table saved.";
        _organTable = OrganDoseTable.Read();
        OrganTableText = _organTable.ToText();
        ApplyMonitoring();
        OnPropertyChanged(nameof(OrganNote));
    }

    [RelayCommand]
    private void ResetOrganTable()
    {
        OrganTableText = string.Empty;
        SaveOrganTable();
    }

    private FlatTreeDataGridSource<OrganExamRow>? _organSource;
    public FlatTreeDataGridSource<OrganExamRow> OrganSource => _organSource ??= BuildOrganSource();

    private FlatTreeDataGridSource<OrganExamRow> BuildOrganSource()
    {
        var source = new FlatTreeDataGridSource<OrganExamRow>(OrganRows);
        source.WithReadOnlyText("Date", r => r.DateText);
        source.WithReadOnlyText("Scanner", r => ScannerOf(r.Study.UnitId));
        source.WithReadOnlyText("Protocol", r => r.ProtocolText);
        source.WithReadOnlyText("CTDIvol (mGy)", r => r.CtdivolText);
        source.WithReadOnlyText("Scan length (cm)", r => r.LengthText);
        source.WithReadOnlyText("Assumed range", r => r.RangeText);
        source.WithReadOnlyText(_organTable.IsPlaceholder ? "Organ doses — " + CtOrganDose.PlaceholderLabel : "Organ doses (mGy, estimate)", r => r.DosesText);
        return source;
    }

    // ------------------------------------------------------------------ loading and applying

    /// <summary>Reads what the CT patient dose views keep apart from the studies: the centering series, the audited units, the saved DRL sets and the organ table.</summary>
    private void LoadCtMore(IReadOnlyList<int> unitIds)
    {
        _ = Loading.Run("the patient centering series", () => (CenteringAudit.ForUnits(unitIds), CenteringAudit.EnabledUnits(), CenteringAudit.ReadLimitMm(), OrganDoseTable.Read(),
            LungScreeningSettings.Read(), ScanLengthSettings.Read(), TypicalValueSettings.Read()), loaded =>
        {
            var (series, enabled, limit, organ, lung, length, typical) = loaded;
            _centeringSeries = series;
            _centeringUnits = enabled;
            if (_organTable.IsPlaceholder != organ.IsPlaceholder && _organSource is not null)
            {
                _organSource = null;   // the column header names the placeholder
                OnPropertyChanged(nameof(OrganSource));
            }

            _organTable = organ;
            _loadingCtSettings = true;
            if (string.IsNullOrEmpty(OrganTableText)) OrganTableText = organ.ToText();
            CenteringLimit = (decimal)limit;
            LungKeywords = lung.KeywordText;
            LungLimit = (decimal)lung.LimitMgy;
            LungStandardDiameter = (decimal)lung.StandardDiameterCm;
            ScanLengthPercentile = (decimal?)length.Percentile;
            ScanLengthMultiple = (decimal?)length.Multiple;
            ScanLengthMinimum = length.MinimumStudies;
            TypicalMinimumExams = typical.MinimumExams;
            TypicalMinimumEntities = typical.MinimumEntities;
            TypicalEdgesText = typical.EdgeText;
            _loadingCtSettings = false;
            ReloadDrlSets();
            ApplyMonitoring();
            OnPropertyChanged(nameof(OrganNote));
        });
    }

    private void ResetCtMore()
    {
        _centeringSeries = new List<CenteringSeries>();
        TypicalRows.Clear();
        LungRows.Clear();
        LungAboveExams.Clear();
        ScanLengthRows.Clear();
        ScanLengthFlags.Clear();
        CenteringRows.Clear();
        OrganRows.Clear();
    }

    /// <summary>Fills the five views from the loaded studies and series; returns the summary of the one showing (empty when none does).</summary>
    private string ApplyCtMore(IReadOnlyList<DoseMonitoringStudy> unitStudies)
    {
        var ct = unitStudies.Where(s => s.Kind == DoseMonitoringStats.KindCt).ToList();
        TypicalRows.ReplaceAll(DoseTypicalValues.Compute(ct, EntityName, TypicalSettings, TypicalShowEntities));

        var lung = LungSettings;
        var exams = LungScreeningDose.Exams(ct, lung);
        LungRows.ReplaceAll(LungScreeningDose.ByScanner(exams, s => ScannerOf(s.UnitId)));
        LungAboveExams.ReplaceAll(exams.Where(e => e.IsAbove).Take(200));

        var (lengthRows, flags) = ScanLengthOutliers.Analyse(ct, ScanLengthSettingsNow);
        ScanLengthRows.ReplaceAll(lengthRows);
        ScanLengthFlags.ReplaceAll(flags.Take(200));

        var scope = _centeringSeries.Where(s => InMonitoringScope(s.UnitId)).ToList();
        CenteringRows.ReplaceAll(CenteringAudit.Rows(scope, ScannerOf, (double?)CenteringLimit is > 0 and var l ? l : CenteringAudit.DefaultLimitMm));
        var picked = MonitoringUnit?.Unit?.id;
        _settingAudit = true;
        AuditPickedUnit = picked is { } p && _centeringUnits.Contains(p);
        _settingAudit = false;
        OnPropertyChanged(nameof(CanSetAudit));
        OnPropertyChanged(nameof(CenteringStateText));

        OrganRows.ReplaceAll(OrganExamRows(ct));
        foreach (var name in new[] { nameof(HasTypicalRows), nameof(HasLungRows), nameof(HasLungAbove), nameof(HasScanLengthRows), nameof(HasScanLengthFlags), nameof(HasCenteringRows), nameof(HasOrganRows) })
            OnPropertyChanged(name);
        if (!_monitoringLoaded) return string.Empty;

        if (IsTypicalMonitoring)
        {
            var summary = TypicalRows.Where(r => r.IsSummary).ToList();
            return summary.Count == 0 ? "No CT studies imported yet"
                : $"{summary.Count.Plural("protocol and size band", "protocols and size bands")} · {summary.Count(r => r.Label == TypicalLabel.LocalDrl)} with a local DRL";
        }

        if (IsLungMonitoring)
        {
            var total = LungRows.FirstOrDefault();
            return total is null ? "No lung screening exams: mark a protocol with a keyword below" : $"{total.Exams.Plural("lung screening exam")} · {total.CompliantText} compliant · size known for {total.CoverageText}";
        }

        if (IsScanLengthMonitoring)
        {
            var flagged = ScanLengthRows.Sum(r => r.EnoughStudies ? r.Flagged : 0);
            return ScanLengthRows.Count == 0 ? "No CT studies imported yet" : $"{ScanLengthRows.Count.Plural("protocol")} · {flagged.Plural("exam")} flagged";
        }

        if (IsCenteringMonitoring)
            return scope.Count == 0 ? CenteringStateText : $"{scope.Count.Plural("CT series")} measured · {CenteringRows.Count(r => r.IsTotal).Plural("scanner")}";

        return OrganRows.Count == 0 ? "No CT studies with a CTDIvol and a known body region" : $"{OrganRows.Count.Plural("exam")} · {(_organTable.IsPlaceholder ? "placeholder coefficients" : "table: " + _organTable.Source)}";
    }

    private IEnumerable<OrganExamRow> OrganExamRows(IReadOnlyList<DoseMonitoringStudy> ct)
    {
        if (!IsOrganMonitoring) yield break;   // the per-exam table is built only while it shows
        foreach (var s in ct.Where(s => s.CtdivolMgy is > 0).Take(300))
        {
            if (ScanLengthOutliers.LengthOf(s) is not { } length) continue;
            if (CtOrganDose.RangeFor(_organTable, s.Protocol, s.TargetRegion, length.LengthCm) is not { } range) continue;
            var diameter = DoseSsde.DiameterFrom(s.SsdeMgy, s.CtdivolMgy, s.PhantomCm);
            var doses = CtOrganDose.Compute(_organTable, s.CtdivolMgy!.Value, 0, range.Start, range.End, diameter, phantomCm: s.PhantomCm == 16 ? 16 : 32, includeSexSpecific: false).Where(d => d.DoseMgy >= 0.05).Take(4).ToList();
            if (doses.Count == 0) continue;
            yield return new OrganExamRow(s, $"From {range.StartName}, {length.LengthCm.ToString("0", CultureInfo.CurrentCulture)} cm", length.LengthCm,
                (_organTable.IsPlaceholder ? CtOrganDose.PlaceholderLabel + ": " : string.Empty) + string.Join(" · ", doses.Select(d => $"{d.Organ} {DoseMonitoringStats.Format(d.DoseMgy)}")), _organTable.IsPlaceholder);
        }
    }

    // ------------------------------------------------------------------ CSV

    private bool CanExportCtMore => IsTypicalMonitoring ? HasTypicalRows : IsLungMonitoring ? HasLungRows : IsScanLengthMonitoring ? HasScanLengthRows
        : IsCenteringMonitoring ? HasCenteringRows : HasOrganRows;

    private string CtMoreCsv() => IsTypicalMonitoring ? CsvWriter.Build(DoseTypicalValues.CsvHeaders, DoseTypicalValues.CsvRows(TypicalRows))
        : IsLungMonitoring ? CsvWriter.Build(LungScreeningDose.CsvHeaders, LungScreeningDose.CsvRows(LungRows, LungSettings))
        : IsScanLengthMonitoring ? CsvWriter.Build(ScanLengthOutliers.CsvHeaders, ScanLengthOutliers.CsvRows(ScanLengthRows))
        : IsCenteringMonitoring ? CsvWriter.Build(CenteringAudit.CsvHeaders, CenteringAudit.CsvRows(CenteringRows))
        : (_organTable.IsPlaceholder ? CsvWriter.Build([CtOrganDose.PlaceholderLabel], []) : string.Empty) +
          CsvWriter.Build(["Date", "Protocol", "CTDIvol (mGy)", "Scan length (cm)", "Assumed range", _organTable.IsPlaceholder ? "Organ doses — " + CtOrganDose.PlaceholderLabel : "Organ doses (mGy, estimate)"],
            OrganRows.Select(r => (IEnumerable<string?>)[r.DateText, r.ProtocolText, r.CtdivolText, r.LengthText, r.RangeText, r.DosesText]).Append([OrganNote]));

    private string CtMoreCsvKind => IsTypicalMonitoring ? "typical_values" : IsLungMonitoring ? "lung_screening_dose" : IsScanLengthMonitoring ? "scan_length"
        : IsCenteringMonitoring ? "patient_centering" : "organ_doses";
}
