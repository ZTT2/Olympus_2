using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// The ACR CT phantom analysis on real scans (the plan's Phase 1 gate). Opt-in: set OLYMPUS_ACR_CT_DIR to a folder whose sub-folders
/// each hold one ACR CT series; without it the test is skipped. OLYMPUS_ACR_OUT (optional) names a folder for one CSV per series
/// (stations, ROIs and results) for an overlay check.
/// </summary>
public class PhantomAnalysisRealDataTests
{
    [Fact]
    public async System.Threading.Tasks.Task Every_real_ACR_CT_series_is_located_and_measured()
    {
        string? root = Environment.GetEnvironmentVariable("OLYMPUS_ACR_CT_DIR");
        if (root is null || !Directory.Exists(root)) Assert.Skip("Set OLYMPUS_ACR_CT_DIR to run the real-scan check.");
        string? output = Environment.GetEnvironmentVariable("OLYMPUS_ACR_OUT");
        var analyzer = new AcrCt464Analyzer();
        int analysed = 0;
        foreach (string folder in Directory.GetDirectories(root))
        {
            var scan = await DicomSeriesLoader.ScanAsync([folder], null, TestContext.Current.CancellationToken);
            foreach (var series in scan.Series.Where(s => s.Modality == "CT" && s.FrameCount > 4))
            {
                var input = PhantomQaSeries.From(series, cancellationToken: TestContext.Current.CancellationToken);
                if (analyzer.CanAnalyse(input) is not null) continue; // a topogram
                var result = analyzer.Analyse(PhantomAnalysisInputs.Of(AcrCt464Analyzer.AxialRole, input),
                    PhantomAnalysisSettings.For(AcrCt464Analyzer.Acr2017Preset), TestContext.Current.CancellationToken);
                analysed++;
                if (output is not null) File.WriteAllText(Path.Combine(output, Path.GetFileName(folder) + ".csv"), Csv(result), Encoding.UTF8);
                Assert.All(result.Fit.Stations, s => Assert.NotEqual(StationState.Missing, s.State));
                Assert.Equal(StationState.Found, result.Fit.Stations[0].State);
                var m = result.Metrics.ToDictionary(x => x.Test);
                Assert.InRange(m["ct-number:air"].Measured!.Value, -1050, -950);
                Assert.InRange(m["ct-number:bone"].Measured!.Value, 800, 1000);
                Assert.InRange(m["ct-number:water"].Measured!.Value, -10, 10);
                Assert.InRange(m["uniformity"].Measured!.Value, 0, 10);
                Assert.InRange(m["resolution"].Measured!.Value, 5, 9); // standard and head kernels resolve 6–8 lp/cm
                Assert.True(m["slice-width"].Manual);
                if (m[AcrCt464Analyzer.DistanceTest].Measured is { } beads) Assert.InRange(beads, 97, 103);   // the module-3 beads, 100 mm apart
                Assert.InRange(result.Readings[PhantomReadings.Mean("water")], -10, 10);
                Assert.DoesNotContain(result.Metrics, x => x.Test.StartsWith("d-prime", StringComparison.Ordinal));
            }
        }
        Assert.True(analysed > 0, "No ACR CT series were found under OLYMPUS_ACR_CT_DIR.");
    }

    private static string Csv(PhantomAnalysisResult r)
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine(string.Create(c, $"fit,{r.Fit.RotationDeg:0.###},{r.Fit.Reversed}"));
        foreach (var s in r.Fit.Stations) sb.AppendLine(string.Create(c, $"station,{s.Station},{s.ViewerIndex},{s.ZMm},{s.CentreXMm},{s.CentreYMm},{s.State}"));
        foreach (var o in r.Rois) sb.AppendLine(string.Create(c, $"roi,{o.Id},{o.Station},{o.ZMm},{o.XMm},{o.YMm},{o.RadiusMm}"));
        foreach (var m in r.Metrics) sb.AppendLine(string.Create(c, $"metric,{m.Test},\"{m.Label}\",{m.Measured},{m.Missing},\"{m.Detail}\""));
        foreach (var n in r.Fit.Notes) sb.AppendLine($"note,\"{n}\"");
        foreach (var (key, value) in r.Readings) sb.AppendLine(string.Create(c, $"reading,{key},{value:0.###}"));
        return sb.ToString();
    }
}
