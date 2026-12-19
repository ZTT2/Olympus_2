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
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.ViewModels;

/// <summary>A study at or above a notification level, offered for a dose report (DOS.06).</summary>
public sealed record DoseFlaggedStudy(DoseMonitoringStudy Study, string Text);

/// <summary>
/// Dose Monitoring extras: the Show choice (CT protocols · Paediatric CT bands · X-ray and fluoroscopy, DOS.05 and DOS.15), the selected
/// protocol's monthly trend (DOS.04) and the flagged studies with Create Dose Report (DOS.06).
/// </summary>
public partial class DosimetryViewModel
{
    public const string MonitorCt = "CT protocols", MonitorPaediatric = "Paediatric CT bands", MonitorProjection = "X-ray and fluoroscopy";

    public IReadOnlyList<string> MonitoringShows { get; } = new[] { MonitorCt, MonitorPaediatric, MonitorProjection, MonitorOperators, MonitorMammo, MonitorMr,
        MonitorTypical, MonitorLung, MonitorScanLength, MonitorCentering, MonitorOrgan };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCtMonitoring), nameof(IsPaediatricMonitoring), nameof(IsProjectionMonitoring), nameof(MonitoringSourceText),
        nameof(IsOperatorMonitoring), nameof(IsMammoMonitoring), nameof(IsMrMonitoring), nameof(IsMoreMonitoring), nameof(ImportButtonText), nameof(ImportButtonTip),
        nameof(IsTypicalMonitoring), nameof(IsLungMonitoring), nameof(IsScanLengthMonitoring), nameof(IsCenteringMonitoring), nameof(IsOrganMonitoring), nameof(IsCtMoreMonitoring),
        nameof(IsDataMoreMonitoring), nameof(MonitoringEmptyHint))]
    private string _monitoringShow = MonitorCt;

    public bool IsCtMonitoring => MonitoringShow == MonitorCt;
    public bool IsPaediatricMonitoring => MonitoringShow == MonitorPaediatric;
    public bool IsProjectionMonitoring => MonitoringShow == MonitorProjection;

    /// <summary>The source line under the table: the adult DRLs, the paediatric DRLs, or what the projection view compares.</summary>
    public string MonitoringSourceText => MonitoringShow switch
    {
        MonitorPaediatric => DoseMonitoringTrends.PaediatricSource + " A band needs the patient's age (and weight for chest) in the dose report.",
        MonitorProjection => "KAP and Ka,r from the units' dose reports" + (ApplyDisplayFactors ? ", times each unit's display factor" : ", as the units displayed them") +
                             ". The last column counts studies whose Ka,r (at the reference point, not the skin) reaches the practice's lowest fluoroscopy notification level.",
        MonitorOperators => "Ka,r and KAP of the X-ray and fluoroscopy studies by procedure and operator, from the operator or performing physician the dose report names " +
                            "(many name nobody). Operators show as Operator A, B… unless Show names is on; an operator is compared with the procedure's median only with the minimum number of cases. " +
                            "Operator names are read when a report is imported and stay on this computer.",
        MonitorMammo => BreastNote,
        MonitorMr => MrNote,
        MonitorTypical => TypicalNote,
        MonitorLung => LungNote,
        MonitorScanLength => ScanLengthNote,
        MonitorCentering => CenteringNote,
        MonitorOrgan => OrganNote,
        _ => DoseReferenceLevels.Source
    };

    partial void OnMonitoringShowChanged(string value) => ApplyMonitoring();   // the batch 5 views are told by the NotifyPropertyChangedFor list above

    public BulkObservableCollection<DosePaediatricStats> PaediatricRows { get; } = new();
    public BulkObservableCollection<DoseProjectionStats> ProjectionRows { get; } = new();
    public BulkObservableCollection<DoseFlaggedStudy> FlaggedStudies { get; } = new();

    public bool HasPaediatricRows => PaediatricRows.Count > 0;
    public bool HasProjectionRows => ProjectionRows.Count > 0;
    public bool HasFlaggedStudies => FlaggedStudies.Count > 0 && !IsMoreMonitoring;

    /// <summary>The table of the Show choice has rows.</summary>
    public bool HasShownMonitoringRows => IsCtMonitoring ? HasMonitoringRows : IsPaediatricMonitoring ? HasPaediatricRows : IsProjectionMonitoring ? HasProjectionRows
        : IsOperatorMonitoring ? HasOperatorRows : IsMammoMonitoring ? HasMammoRows : IsMrMonitoring ? HasMrRows
        : IsTypicalMonitoring ? HasTypicalRows : IsLungMonitoring ? HasLungRows : IsScanLengthMonitoring ? HasScanLengthRows : IsCenteringMonitoring ? HasCenteringRows : HasOrganRows;

    private FlatTreeDataGridSource<DosePaediatricStats>? _paediatricSource;
    private FlatTreeDataGridSource<DoseProjectionStats>? _projectionSource;

    public FlatTreeDataGridSource<DosePaediatricStats> PaediatricSource => _paediatricSource ??= BuildPaediatricSource();
    public FlatTreeDataGridSource<DoseProjectionStats> ProjectionSource => _projectionSource ??= BuildProjectionSource();

    /// <summary>The paediatric and projection tables, the flagged studies and the trend of the unit's studies of every kind.</summary>
    private string ApplyMonitoringExtras(IReadOnlyList<DoseMonitoringStudy> unitStudies)
    {
        var more = ApplyMore(unitStudies);   // batch 5: operators, mammography, MR
        var ct = unitStudies.Where(s => s.Kind == DoseMonitoringStats.KindCt).ToList();
        var projection = WithDisplayFactors(unitStudies.Where(s => s.Kind != DoseMonitoringStats.KindCt).ToList());   // B3.07, when switched on
        UpdateDisplayFactorText(projection);
        var fluoroLevels = ScopeLevels(DoseReport.Fluoroscopy);
        var ctLevels = ScopeLevels(DoseReport.Ct);
        PaediatricRows.ReplaceAll(DoseMonitoringTrends.ByBand(ct));
        ProjectionRows.ReplaceAll(DoseMonitoringTrends.ByProjectionProtocol(projection, fluoroLevels));
        var flagged = unitStudies.Where(s => s.Kind == DoseMonitoringStats.KindCt).Concat(projection).Where(s => DoseMonitoringTrends.IsFlagged(s, ctLevels, fluoroLevels) &&
                                             (IsProjectionMonitoring ? s.Kind != DoseMonitoringStats.KindCt : s.Kind == DoseMonitoringStats.KindCt))
            .OrderByDescending(s => s.StudyDate).Take(50)
            .Select(s => new DoseFlaggedStudy(s, FlaggedText(s))).ToList();
        FlaggedStudies.ReplaceAll(flagged);
        foreach (var name in new[] { nameof(HasPaediatricRows), nameof(HasProjectionRows), nameof(HasFlaggedStudies), nameof(HasShownMonitoringRows) })
            OnPropertyChanged(name);
        UpdateTrend();

        if (!_monitoringLoaded) return string.Empty;
        if (IsMoreMonitoring) return more;
        if (IsPaediatricMonitoring)
        {
            var banded = PaediatricRows.Sum(r => r.Count);
            return banded == 0 ? "No paediatric head or chest CT studies with the patient's age" :
                $"{banded.Plural("study", "studies")} · {PaediatricRows.Count.Plural("band")}" +
                (PaediatricRows.Count(r => r.IsAbove) is > 0 and var above ? $" · {above.Plural("median")} above a DRL" : string.Empty);
        }

        return projection.Count == 0 ? "No X-ray or fluoroscopy studies imported" :
            $"{projection.Count.Plural("study", "studies")} · {ProjectionRows.Count.Plural("protocol")}" +
            (flagged.Count > 0 ? $" · {flagged.Count.Plural("study", "studies")} at a notification level" : string.Empty);
    }

    private static string FlaggedText(DoseMonitoringStudy s)
    {
        var date = s.StudyDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "No date";
        var value = s.Kind == DoseMonitoringStats.KindCt
            ? $"DLP {DoseMonitoringStats.Format(s.DlpMgyCm)} mGy·cm"
            : $"Ka,r {DoseMonitoringStats.Format(s.AirKermaMgy / 1000)} Gy";
        return $"{date} · {s.Protocol ?? "(no protocol)"} · {value}";
    }

    /// <summary>Create Dose Report: a new report in the editor with the study's values; the physicist adds the patient (DOS.06).</summary>
    [RelayCommand]
    private void CreateReportFromStudy(DoseFlaggedStudy? flagged)
    {
        if (!CanEdit || flagged is null || !_units.TryGetValue(flagged.Study.UnitId, out var unit) || unit.SiteID is not { } siteId) return;
        Open(DoseMonitoringTrends.ToReportDraft(flagged.Study, siteId), copy: false, prefill: true);
    }

    // ------------------------------------------------------------------ the protocol trend (DOS.04)

    /// <summary>The CT protocol row whose trend is shown (picked in the table).</summary>
    [ObservableProperty] private DoseProtocolStats? _trendProtocol;

    partial void OnTrendProtocolChanged(DoseProtocolStats? value) => UpdateTrend();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasTrend))]
    private IReadOnlyList<DoseMonthPoint> _trendPoints = Array.Empty<DoseMonthPoint>();

    public bool HasTrend => IsCtMonitoring && TrendProtocol is not null && TrendPoints.Count > 0;

    [ObservableProperty] private string _trendTitle = string.Empty;
    [ObservableProperty] private string? _trendChange;
    [ObservableProperty] private double? _trendDlpReference;
    [ObservableProperty] private double? _trendCtdivolReference;

    private void UpdateTrend()
    {
        if (TrendProtocol is not { } row || !IsCtMonitoring)
        {
            TrendPoints = Array.Empty<DoseMonthPoint>();
            return;
        }

        var unitId = MonitoringUnit?.Unit?.id;
        var studies = _monitoringStudies.Where(s => s.Kind == DoseMonitoringStats.KindCt && (unitId is null || s.UnitId == unitId));
        TrendPoints = DoseMonitoringTrends.Monthly(studies, row.Protocol);
        TrendTitle = $"{row.Protocol}: monthly median";
        TrendChange = DoseMonitoringTrends.ChangeText(TrendPoints) ?? (TrendPoints.Count > 0 ? "A change shows from 4 months of studies." : null);
        TrendDlpReference = row.Drl?.DlpMgyCm;
        TrendCtdivolReference = row.Drl?.CtdivolMgy;
        OnPropertyChanged(nameof(HasTrend));
    }

    [RelayCommand]
    private void CloseTrend() => TrendProtocol = null;

    private FlatTreeDataGridSource<DosePaediatricStats> BuildPaediatricSource()
    {
        var source = new FlatTreeDataGridSource<DosePaediatricStats>(PaediatricRows);
        source.WithReadOnlyText("Band", r => r.BandText);
        source.WithReadOnlyText("Studies", r => r.CountText);
        source.WithReadOnlyText("CTDIvol median (mGy)", r => r.CtdivolText);
        source.WithReadOnlyText("DLP median (mGy·cm)", r => r.DlpText);
        source.WithReadOnlyText("SSDE median (mGy)", r => r.SsdeText);
        source.WithReadOnlyText("Paediatric DRL", r => r.DrlText);
        source.Columns.Add(new TemplateColumn<DosePaediatricStats>("Compared with DRL",
            new FuncDataTemplate<DosePaediatricStats>((row, _) => StatusBadgeCell.Create(row?.StateText, row?.StateClass)), null!, null,
            new TemplateColumnOptions<DosePaediatricStats> { CanUserResizeColumn = true }));
        return source;
    }

    private FlatTreeDataGridSource<DoseProjectionStats> BuildProjectionSource()
    {
        var source = new FlatTreeDataGridSource<DoseProjectionStats>(ProjectionRows);
        source.WithReadOnlyText("Protocol", r => r.Protocol);
        source.WithReadOnlyText("Studies", r => r.CountText);
        source.WithReadOnlyText("KAP median / 75th (Gy·cm²)", r => r.KapText);
        source.WithReadOnlyText("Ka,r median / highest (mGy)", r => r.KarText);
        source.WithReadOnlyText("At a notification level", r => r.AboveText);
        return source;
    }
}
