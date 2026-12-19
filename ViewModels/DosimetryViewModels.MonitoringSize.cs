using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Charts;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels;

/// <summary>
/// Dose Monitoring's dose-against-size curve (B4.03): beside the picked protocol's trend, its studies' CTDIvol against the patient size
/// their dose reports give, the bin medians, the DRL and (one unit chosen) the unit's tapered-phantom AEC curve (B4.02); and how many
/// studies carry a size, per scanner (older reports carry none).
/// </summary>
public partial class DosimetryViewModel
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSizeChart))]
    private XyChart? _sizeChart;

    public bool HasSizeChart => SizeChart is not null;

    /// <summary>"Patient size: CT-1 64 % of 220 studies have a size (WED 120, From SSDE 21) · …", or why there is no curve.</summary>
    [ObservableProperty] private string _sizeCoverageText = string.Empty;

    /// <summary>Reads a unit's newest AEC curve overlay (tests set their own; reads files).</summary>
    public Func<int, AecOverlay?> ReadAecOverlay { get; set; } = unitId =>
        PhantomAnalysisHistory.Newest(unitId, Olympus.PhantomQa.Ct.AecCurveAnalyzer.AnalyzerId) is { } kept && kept.Analysis.Readings is { } readings
            ? DoseSizeCurves.OverlayFrom(readings, kept.Date)
            : null;

    /// <summary>The last read of the AEC overlay (tests await it).</summary>
    public Task SizeCurveTask { get; private set; } = Task.CompletedTask;

    private int? _aecUnit;
    private AecOverlay? _aec;

    /// <summary>Redraws the size curve of the picked protocol; reads the unit's AEC overlay first when the unit changed.</summary>
    private void UpdateSizeCurve()
    {
        if (TrendProtocol is not { } row || !IsCtMonitoring)
        {
            SizeChart = null;
            SizeCoverageText = string.Empty;
            return;
        }
        var unitId = MonitoringUnit?.Unit?.id;
        var studies = _monitoringStudies.Where(s => s.Kind == DoseMonitoringStats.KindCt && (unitId is null || s.UnitId == unitId)).ToList();
        var coverage = DoseSizeCurves.Coverage(studies)
            .Select(c => (_units.TryGetValue(c.UnitId, out var u) ? UnitLabel(u) : "Unit") + ": " + c.Text);
        SizeCoverageText = "Patient size · " + string.Join(" · ", coverage);
        SizeChart = DoseSizeCurves.Chart(studies, row.Protocol, row.Drl, unitId is null ? null : _aec is not null && _aecUnit == unitId ? _aec : null);
        if (SizeChart is null) SizeCoverageText = "No study of this protocol has a patient size in its dose report. " + SizeCoverageText;
        if (unitId is { } id && _aecUnit != id) SizeCurveTask = LoadAecOverlayAsync(id);
    }

    private async Task LoadAecOverlayAsync(int unitId)
    {
        _aecUnit = unitId;
        _aec = null;
        try
        {
            var read = ReadAecOverlay;
            var overlay = await Task.Run(() => read(unitId));
            if (_aecUnit != unitId) return;
            _aec = overlay;
            if (overlay is not null) UpdateSizeCurve();
        }
        catch (System.IO.IOException e) { NoAecOverlay(e); }
        catch (UnauthorizedAccessException e) { NoAecOverlay(e); }
        catch (InvalidOperationException e) { NoAecOverlay(e); }
    }

    private static void NoAecOverlay(Exception e) => LogService.Warn("Dose Monitoring: the unit's AEC curve could not be read.", e);
}
