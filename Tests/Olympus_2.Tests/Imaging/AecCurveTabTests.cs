using Avalonia.Headless.XUnit;
using FellowOakDicom;
using Olympus.PhantomQa.Ct;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// The CT AEC curve (B4.02) on the viewer's QA tab: a stepped water phantom written as DICOM with a tube current per image that follows
/// mA = 100 · exp(0.1 · WED/cm), read back through the app's series reader.
/// </summary>
public class AecCurveTabTests
{
    private static readonly double[] Diameters = [140, 180, 220, 260, 300];

    private static TempFolder SteppedPhantom()
    {
        var t = new TempFolder();
        string series = DicomUIDGenerator.GenerateDerivedFromUUID().UID, study = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        for (int k = 0; k < Diameters.Length; k++)
        {
            double r = Diameters[k] / 2;
            var ds = SyntheticDicom.CtSlice(size: 128, spacing: 3, z: 10 * k, hu: (x, y) => x * x + y * y <= r * r ? 0 : -1000,
                seriesUid: series, studyUid: study, instance: k + 1, seriesDescription: "AEC tapered phantom");
            double ma = 100 * Math.Exp(0.1 * Diameters[k] / 10);
            ds.AddOrUpdate(DicomTag.XRayTubeCurrent, Math.Round(ma).ToString(System.Globalization.CultureInfo.InvariantCulture));
            new DicomFile(ds).Save(t.File($"s{k}.dcm"));
        }
        return t;
    }

    [AvaloniaFact]
    public async Task A_tapered_phantom_gives_its_aec_curve_with_the_reference_wed_option()
    {
        using var t = SteppedPhantom();
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync([t.Path]);
        var item = vm.Series.Single();
        vm.OpenInPane(item);
        await vm.ActivePane.LoadTask;
        vm.SelectedSideTab = SidePanelTab.PhantomAnalysis;
        await vm.PhantomAnalysis.WorkTask;
        var tab = vm.PhantomAnalysis;

        Assert.True(tab.HasResults, tab.ErrorText ?? tab.EmptyText);
        Assert.Equal(AecCurveAnalyzer.AnalyzerId, tab.SelectedAnalyzer?.Id);
        Assert.True(tab.HasCurves);
        var chart = Assert.Single(tab.Curves);
        Assert.Equal(2, chart.Series.Count);
        Assert.Equal(Diameters.Length, chart.Series[0].Points.Count);
        Assert.True(tab.HasOptions);
        Assert.Contains(tab.Lines, l => l.Test == AecCurveAnalyzer.SlopeTest && l.MeasuredText.StartsWith("10.", StringComparison.Ordinal));   // e^0.1 − 1

        var input = PhantomQaSeries.From(item.Series, cancellationToken: TestContext.Current.CancellationToken);
        Assert.All(input.Slices, s => Assert.NotNull(s.TubeCurrentMa));

        tab.OptionRows.Single().Value = 20;
        tab.ApplyOptionsCommand.Execute(null);
        await tab.WorkTask;
        Assert.Contains(tab.Lines, l => l.Test == AecCurveAnalyzer.AtReferenceTest && l.Label.Contains("20 cm", StringComparison.Ordinal));
    }

    [Fact]
    public void Same_model_peers_take_each_units_newest_analysis_and_d_prime_history_only_comparable_ctdivol()
    {
        var older = new ImageSeries { Id = 1, UnitId = 7, CreatedAt = new DateTime(2026, 1, 1) };
        var newer = new ImageSeries { Id = 2, UnitId = 7, CreatedAt = new DateTime(2026, 6, 1) };
        var other = new ImageSeries { Id = 3, UnitId = 8, CreatedAt = new DateTime(2026, 3, 1) };
        StoredPhantomAnalysis Stored(double slope, string analyzer = AecCurveAnalyzer.AnalyzerId) =>
            new(analyzer, AecCurveAnalyzer.Preset, new(), new() { [AecCurveAnalyzer.SlopeTest] = slope }, new(), DateTime.UtcNow);
        var stored = new Dictionary<int, StoredPhantomAnalysis> { [1] = Stored(5), [2] = Stored(7), [3] = Stored(9, "water-ct") };
        var peers = PhantomAnalysisHistory.LatestPerUnit([older, newer, other], AecCurveAnalyzer.AnalyzerId, s => stored[s.Id]);
        var point = Assert.Single(peers);
        Assert.Equal(7, point.Values[AecCurveAnalyzer.SlopeTest]);

        PhantomHistoryPoint P(double ctdi) => new(DateTime.Today, new Dictionary<string, double> { ["ctdivol"] = ctdi, ["d"] = 1 });
        var kept = PhantomAnalysisHistory.Comparable([P(10), P(10.4), P(12)], new Dictionary<string, double> { ["ctdivol"] = 10.2 }, ["ctdivol"], 5);
        Assert.Equal(2, kept.Count);
        Assert.Equal(3, PhantomAnalysisHistory.Comparable([P(10), P(10.4), P(12)], new Dictionary<string, double>(), [], 5).Count);
    }
}
