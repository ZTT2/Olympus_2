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

    /// <summary>
    /// The ACR MRI large phantom analysis on a real study (ADD-015 Phase 2): set OLYMPUS_ACR_MR_DIR to a folder holding one study's ACR
    /// series (the 11-slice axials and the sagittal localizer). Every axial is measured, and the T1 and T2 fill the MRI practice suite.
    /// </summary>
    [Fact]
    public async System.Threading.Tasks.Task A_real_ACR_MRI_study_is_measured_and_fills_the_MRI_suite()
    {
        string? root = Environment.GetEnvironmentVariable("OLYMPUS_ACR_MR_DIR");
        if (root is null || !Directory.Exists(root)) Assert.Skip("Set OLYMPUS_ACR_MR_DIR to run the real-scan check.");
        string? output = Environment.GetEnvironmentVariable("OLYMPUS_ACR_OUT");
        var token = TestContext.Current.CancellationToken;
        var analyzer = new Olympus.PhantomQa.Mr.AcrMriLargeAnalyzer();
        var scan = await DicomSeriesLoader.ScanAsync([root], null, token);
        var localizer = scan.Series.Where(s => s.Modality == "MR" && s.FrameCount < 4).Select(s => PhantomQaSeries.From(s, cancellationToken: token)).FirstOrDefault();
        var sources = new System.Collections.Generic.List<Olympus_2.Models.Testing.Suites.PhantomFillSource>();
        foreach (var series in scan.Series.Where(s => s.Modality == "MR" && s.FrameCount == Olympus.PhantomQa.Mr.AcrMriLargeAnalyzer.SliceCount))
        {
            var input = PhantomQaSeries.From(series, cancellationToken: token);
            var inputs = new System.Collections.Generic.Dictionary<string, QaSeries> { [Olympus.PhantomQa.Mr.AcrMriLargeAnalyzer.AxialRole] = input };
            if (localizer is not null) inputs[Olympus.PhantomQa.Mr.AcrMriLargeAnalyzer.LocalizerRole] = localizer;
            var result = analyzer.Analyse(new PhantomAnalysisInputs(inputs), PhantomAnalysisSettings.For(Olympus.PhantomQa.Mr.AcrMriLargeAnalyzer.Acr2005Preset), token);
            string name = series.Description is { Length: > 0 } d ? d : "series";
            if (output is not null) File.WriteAllText(Path.Combine(output, "mr-" + string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".csv"), Csv(result), Encoding.UTF8);
            var m = result.Metrics.ToDictionary(x => x.Test);
            Assert.InRange(m["geometric:slice-5"].Measured!.Value, 186, 194);
            Assert.InRange(m["piu"].Measured!.Value, 80, 100);
            Assert.InRange(m["slice-thickness"].Measured!.Value, 3.5, 8);   // a sanity range: the IA Palmer Sola 2026 study reads 5.9–7.2 mm
            Assert.True(result.Readings.ContainsKey(PhantomReadings.EchoTimeMs));
            sources.Add(new Olympus_2.Models.Testing.Suites.PhantomFillSource(name, analyzer.Id, analyzer.GuessFamily(input), new System.Collections.Generic.Dictionary<string, double>(),
                new System.Collections.Generic.Dictionary<string, double>(), result.Readings, name));
        }
        Assert.True(sources.Count >= 2, "Expected the ACR T1 and T2 series under OLYMPUS_ACR_MR_DIR.");
        var file = Olympus_2.Models.Testing.Suites.PracticeDefaults.Files.Single(f => f.Modality == Olympus_2.Data.Modalities.MRI).SuiteFile;
        var pages = Olympus_2.Models.Testing.Suites.SuiteJson.ReadFile(Olympus_2.Models.Testing.Suites.PracticeDefaults.ReadResource(file)).Result.Definition!.Pages;
        var plan = Olympus_2.Models.Testing.Suites.PhantomReadingMap.Plan(sources, pages, (_, _, _, _) => null, CultureInfo.InvariantCulture);
        if (output is not null)
            File.WriteAllLines(Path.Combine(output, "mr-fill.csv"), plan.Cells.Select(c => $"{c.TableId},{c.Row},{c.ColumnId},{c.New},{c.Source}").Concat(plan.Notes.Select(n => "note," + n)));
        Assert.Contains(plan.Cells, c => c.TableId == "volume" && c.Row == 1 && c.ColumnId == "sigMean");
        Assert.Contains(plan.Cells, c => c.TableId == "volume" && c.Row == 2 && c.ColumnId == "sigMean");
        Assert.Contains(plan.Cells, c => c.TableId == "protocols" && c.Row == 2 && c.ColumnId == "topLength");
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
