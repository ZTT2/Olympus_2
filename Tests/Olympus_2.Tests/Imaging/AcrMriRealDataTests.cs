using System;
using System.IO;
using System.Linq;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Mr;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// The ACR MRI analysis on real scans (ADD-015 Phase 4). Opt-in: set OLYMPUS_ACR_MR_DIR to a folder holding one study's ACR MRI series
/// (the sagittal localizer and the 11-slice axial series, enhanced multi-frame or not); skipped otherwise. OLYMPUS_ACR_OUT (optional)
/// names a folder for acr-mri.txt, one line of results per series.
/// </summary>
public class AcrMriRealDataTests
{
    [Fact]
    public async System.Threading.Tasks.Task Every_axial_ACR_MRI_series_is_measured()
    {
        string? root = Environment.GetEnvironmentVariable("OLYMPUS_ACR_MR_DIR");
        if (root is null || !Directory.Exists(root)) Assert.Skip("Set OLYMPUS_ACR_MR_DIR to run the real-scan check.");
        var scan = await DicomSeriesLoader.ScanAsync([root], null, TestContext.Current.CancellationToken);
        var analyzer = new AcrMriLargeAnalyzer();
        var localizer = scan.Series.FirstOrDefault(PhantomQaSeries.IsSagittalLocalizer);
        Assert.NotNull(localizer);
        var localizerInput = PhantomQaSeries.From(localizer!, cancellationToken: TestContext.Current.CancellationToken);
        int analysed = 0;
        foreach (var series in scan.Series.Where(s => s.Modality == "MR" && !ReferenceEquals(s, localizer)))
        {
            var input = PhantomQaSeries.From(series, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Null(analyzer.CanAnalyse(input));
            var result = analyzer.Analyse(new PhantomAnalysisInputs(new System.Collections.Generic.Dictionary<string, QaSeries>
                { [AcrMriLargeAnalyzer.AxialRole] = input, [AcrMriLargeAnalyzer.LocalizerRole] = localizerInput }),
                PhantomAnalysisSettings.For(AcrMriLargeAnalyzer.Acr2005Preset), TestContext.Current.CancellationToken);
            analysed++;
            var m = result.Metrics.ToDictionary(x => x.Test);
            string text = string.Join("; ", result.Metrics.Select(x => $"{x.Test}={x.Measured}{x.Missing}"));
            if (Environment.GetEnvironmentVariable("OLYMPUS_ACR_OUT") is { Length: > 0 } output)
                File.AppendAllText(Path.Combine(output, "acr-mri.txt"), $"{series.Description}: {text}{Environment.NewLine}");
            if (Environment.GetEnvironmentVariable("OLYMPUS_ACR_OUT") is { Length: > 0 } diag)
                foreach (var (slice, i) in input.Slices.Select((s, i) => (s, i)))
                    foreach (var row in MrMeasures.RampRows(new MrPlane(slice.Values, slice.Rows, slice.Columns, slice.RowSpacingMm, slice.ColumnSpacingMm)))
                        File.AppendAllText(Path.Combine(diag, "acr-mri-ramps.txt"), $"{series.Description} #{i} row {row.Row}: central {row.Central:F0} length {row.LengthMm:F1}{Environment.NewLine}");
            Assert.InRange(m["geometric:length"].Measured!.Value, 144, 150); // the 3 T localizer's shaded end reads about 145 mm
            Assert.InRange(m["geometric:slice-1"].Measured!.Value, 188, 192);
            Assert.InRange(m["geometric:slice-5"].Measured!.Value, 188, 192);
            Assert.InRange(m["slice-thickness"].Measured!.Value, 4, 9);
            Assert.InRange(m["slice-position:1"].Measured!.Value, -5, 5);
            Assert.InRange(m["slice-position:11"].Measured!.Value, -5, 5);
            Assert.InRange(m["piu"].Measured!.Value, 80, 100);
            Assert.InRange(m["ghosting"].Measured!.Value, 0, 0.025);
            Assert.True(m["low-contrast"].Manual);
            Assert.Equal(StationState.Found, result.Fit.Stations[0].State);
            Assert.NotEmpty(result.Windows);
        }
        Assert.True(analysed >= 2, "No axial ACR MRI series were found under OLYMPUS_ACR_MR_DIR.");
    }
}
