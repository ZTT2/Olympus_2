using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Imaging;

/// <summary>Result history on the phantom analysis tiles (DCM.07).</summary>
public class PhantomResultHistoryTests
{
    private static PhantomHistoryPoint Point(int day, double noise) =>
        new(new DateTime(2026, 1, day), new Dictionary<string, double> { ["noise"] = noise });

    [Fact]
    public void The_history_is_oldest_first_ends_with_the_value_shown_and_flags_a_drift()
    {
        var earlier = new[] { Point(5, 6.0), Point(1, 5.0), Point(3, 5.5) };
        var h = PhantomResultHistory.For(earlier, "noise", 6.5)!;
        Assert.Equal([5.0, 5.5, 6.0, 6.5], h.Values);
        Assert.Equal("4 analyses", h.Text);

        var drifting = Enumerable.Range(1, 5).Select(d => Point(d, 5.0)).Concat(Enumerable.Range(6, 2).Select(d => Point(d, 6 + d * 0.1)));
        var up = PhantomResultHistory.For(drifting, "noise", 7.5)!;
        Assert.NotNull(up.Drift);
        Assert.EndsWith("drifting up", up.Text);

        Assert.Null(PhantomResultHistory.For([], "noise", 6.5));          // nothing earlier: no sparkline
        Assert.Null(PhantomResultHistory.For(earlier, "ct-water", 0.5));  // the reading was never kept
        Assert.Null(PhantomResultHistory.For(earlier, "noise", null));    // nothing shown now
        var many = Enumerable.Range(1, 20).Select(d => Point(d, d));
        Assert.Equal(PhantomResultHistory.MaxPoints, PhantomResultHistory.For(many, "noise", 21)!.Values.Count);
    }

    [Fact]
    public void Earlier_test_series_of_the_same_unit_scan_setting_and_analyzer_make_the_history()
    {
        var now = new ImageSeries { Id = 10, UnitId = 3, ScanSetting = "ACR – Adult Head", AcquisitionDate = new DateTime(2026, 6, 1) };
        var older = now with { Id = 1, AcquisitionDate = new DateTime(2025, 6, 1), ScanSetting = "acr – adult head " };
        var later = now with { Id = 2, AcquisitionDate = new DateTime(2026, 7, 1) };
        var otherSetting = now with { Id = 3, AcquisitionDate = new DateTime(2025, 1, 1), ScanSetting = "Daily water" };
        var artifact = now with { Id = 4, AcquisitionDate = new DateTime(2025, 1, 1), Kind = SeriesKinds.Artifact };
        var otherAnalyzer = now with { Id = 5, AcquisitionDate = new DateTime(2024, 1, 1) };
        StoredPhantomAnalysis Stored(string analyzer) => new(analyzer, "", [], new Dictionary<string, double> { ["noise"] = 5, ["slice-width"] = 4.6 },
            new Dictionary<string, double> { ["slice-width"] = 5.0 }, DateTime.UtcNow);

        var points = PhantomAnalysisHistory.From(now, [later, otherSetting, artifact, otherAnalyzer, older, now], "acr-ct-464",
            s => Stored(s.Id == 5 ? "water-ct" : "acr-ct-464"));

        var point = Assert.Single(points);
        Assert.Equal(older.AcquisitionDate, point.Date);
        Assert.Equal(5.0, point.Values["slice-width"]);   // the value confirmed by eye
    }

    [AvaloniaFact]
    public async Task A_saved_series_shows_a_sparkline_on_its_results_and_Show_history_turns_it_off()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var acr = PhantomAnalysisTabTests.AcrSeries();
        var scan = await DicomSeriesLoader.ScanAsync([acr.Path], null, TestContext.Current.CancellationToken);
        var result = await SeriesSaver.SaveAsync(new SaveSeriesRequest(Assert.Single(scan.Series), unit.id!.Value, SeriesKinds.Test, "ACR Head", false, null,
            Array.Empty<string>(), null, null, null, null, null, null), null, TestContext.Current.CancellationToken);
        var saved = ImageSeriesManager.Get(result.SeriesId)!;
        using var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true));
        vm.PhantomAnalysis.CanStore = () => false;
        vm.PhantomAnalysis.ReadHistory = (_, _) =>
            [new PhantomHistoryPoint(new DateTime(2025, 1, 1), new Dictionary<string, double> { ["noise"] = 3, ["ct-water"] = 1 }),
             new PhantomHistoryPoint(new DateTime(2025, 6, 1), new Dictionary<string, double> { ["noise"] = 4, ["ct-water"] = 2 })];

        await vm.OpenSavedAsync(saved);
        await vm.ActivePane.LoadTask;
        vm.SelectedSideTab = SidePanelTab.PhantomAnalysis;
        await vm.PhantomAnalysis.WorkTask;

        var tab = vm.PhantomAnalysis;
        Assert.True(tab.HasResults, tab.ErrorText ?? tab.EmptyText);
        var noise = tab.Lines.Single(l => l.Test == "noise");
        Assert.True(noise.HasHistory);
        Assert.Equal(3, noise.History!.Count);
        Assert.Equal([3.0, 4.0], noise.History.Take(2));
        Assert.Equal("3 analyses", noise.HistoryText);

        tab.ShowHistory = false;
        Assert.DoesNotContain(tab.Lines, l => l.HasHistory);
        tab.ShowHistory = true;
        Assert.Contains(tab.Lines, l => l.HasHistory);
    }
}
