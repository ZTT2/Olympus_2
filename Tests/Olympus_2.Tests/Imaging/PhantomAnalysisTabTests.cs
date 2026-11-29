using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FellowOakDicom;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Imaging;

/// <summary>The DICOM Viewer's Phantom analysis tab on a painted ACR CT series imported from DICOM files (ADD-015 Phase 3).</summary>
public class PhantomAnalysisTabTests
{
    private const int Size = 256;
    private const double Spacing = 0.85;

    /// <summary>Writes the ACR phantom (offset and turned a little) as CT files every 10 mm from −20 to 140 mm.</summary>
    internal static TempFolder AcrSeries(string description = "ACR Head")
    {
        var t = new TempFolder();
        var hu = AcrCt464Synthetic.Hu(AcrCt464Synthetic.Pose(6, -4, 0, 3));
        string series = DicomUIDGenerator.GenerateDerivedFromUUID().UID, study = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        int instance = 0;
        for (double z = -20; z <= 140; z += 10)
        {
            double zz = z;
            var ds = SyntheticDicom.CtSlice(size: Size, spacing: Spacing, z: zz, hu: (x, y) => hu(x, y, zz), seriesUid: series, studyUid: study,
                instance: ++instance, seriesDescription: description);
            new DicomFile(ds).Save(t.File(instance.ToString("000", CultureInfo.InvariantCulture) + ".dcm"));
        }
        return t;
    }

    private static async Task<DicomViewerViewModel> OpenAsync(TempFolder t)
    {
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync([t.Path]);
        vm.OpenInPane(vm.Series.Single());
        await vm.ActivePane.LoadTask;
        vm.SelectedSideTab = SidePanelTab.PhantomAnalysis;
        await vm.PhantomAnalysis.WorkTask;
        return vm;
    }

    private static IEnumerable<Annotation> Transient(ViewerPaneViewModel pane) => pane.AllAnnotations().Select(a => a.Annotation).Where(a => a.IsTransient);

    [AvaloniaFact]
    public async Task The_tab_finds_the_phantom_measures_it_and_draws_unsaved_ROIs()
    {
        using var t = AcrSeries();
        using var vm = await OpenAsync(t);
        var tab = vm.PhantomAnalysis;
        Assert.True(tab.HasResults, tab.ErrorText ?? tab.EmptyText);
        Assert.Equal("Adult Head", tab.SelectedFamily.Label);
        Assert.Contains(tab.Lines, l => l.Label == "CT number: Bone");
        Assert.All(tab.Stations, s => Assert.NotNull(s.ViewerIndex));
        Assert.StartsWith("Found", tab.Stations[0].StateText);
        Assert.Equal(12, Transient(vm.ActivePane).Count()); // 5 inserts; rod and background; centre and four edges
        Assert.Single(tab.ManualRows); // the wire count, to confirm by eye
        Assert.Contains("\"CT number: Bone\"", tab.Csv());
    }

    [AvaloniaFact]
    public async Task Choosing_a_row_shows_its_slice_and_window()
    {
        using var t = AcrSeries();
        using var vm = await OpenAsync(t);
        var tab = vm.PhantomAnalysis;
        tab.SelectedLine = tab.Lines.Single(l => l.Test == "uniformity");
        Assert.Equal(tab.Stations[2].ViewerIndex, vm.ActivePane.SliceIndex);
        Assert.Equal(100, vm.ActivePane.Window.Width);
    }

    [AvaloniaFact]
    public async Task A_module_button_pins_the_slice_on_screen()
    {
        using var t = AcrSeries();
        using var vm = await OpenAsync(t);
        var tab = vm.PhantomAnalysis;
        int other = tab.Stations[2].ViewerIndex!.Value + 1; // 10 mm past module 3's centre
        vm.ActivePane.ShowSlice(other, notify: false);
        tab.Stations[2].UseThisSliceCommand.Execute(null);
        await tab.WorkTask;
        Assert.True(tab.Stations[2].IsPinned);
        Assert.Equal(other, tab.Stations[2].ViewerIndex);
        tab.Stations[2].ClearPinCommand.Execute(null);
        await tab.WorkTask;
        Assert.False(tab.Stations[2].IsPinned);
    }

    [AvaloniaFact]
    public async Task Keep_ROIs_makes_them_ordinary_measurements()
    {
        using var t = AcrSeries();
        using var vm = await OpenAsync(t);
        vm.PhantomAnalysis.KeepRoisCommand.Execute(null);
        Assert.Empty(Transient(vm.ActivePane));
        Assert.Equal(12, vm.ActivePane.AllAnnotations().Count());
    }

    [AvaloniaFact]
    public async Task A_confirmed_wire_count_is_judged()
    {
        using var t = AcrSeries();
        using var vm = await OpenAsync(t);
        var tab = vm.PhantomAnalysis;
        tab.SelectedTable = Olympus.Simulation.Criteria.CriteriaTables.Get(Olympus.Simulation.Criteria.CriteriaTables.AcrCt2004);
        var row = tab.ManualRows.Single();
        row.Value = 5;
        row.ConfirmCommand.Execute(null);
        var line = tab.Lines.Single(l => l.Test == "slice-width");
        Assert.Equal("Pass", line.Verdict!.Label);
    }

    [AvaloniaFact]
    public async Task A_short_MR_series_says_the_ACR_analysis_needs_eleven_slices()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteMrSeries(t.Path, 3, size: 64);
        using var vm = await OpenAsync(t);
        Assert.False(vm.PhantomAnalysis.HasResults);
        Assert.Contains("needs the 11-slice axial ACR series", vm.PhantomAnalysis.EmptyText);
        Assert.Contains("3 slices", vm.PhantomAnalysis.EmptyText);
    }

    /// <summary>
    /// UI check (AGENTS §5): the viewer with the Phantom analysis tab, dark theme, desktop and laptop sizes. Set OLYMPUS_PHANTOM_SHOTS
    /// to an output folder to save the .png files (skipped otherwise); OLYMPUS_ACR_SERIES, when set, is a folder of one real ACR CT
    /// series to show instead of the painted one (OLYMPUS_ACR_SERIES_NAME picks a series of it by description).
    /// </summary>
    [AvaloniaFact]
    public async Task Screenshots_of_the_phantom_analysis_tab()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_PHANTOM_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_PHANTOM_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        using var painted = AcrSeries();
        var real = Environment.GetEnvironmentVariable("OLYMPUS_ACR_SERIES");
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync([string.IsNullOrWhiteSpace(real) ? painted.Path : real]);
        var seriesName = Environment.GetEnvironmentVariable("OLYMPUS_ACR_SERIES_NAME");
        vm.OpenInPane(vm.Series.Where(s => string.IsNullOrWhiteSpace(seriesName) || s.Series.Description.Contains(seriesName, StringComparison.OrdinalIgnoreCase)).OrderByDescending(s => s.Series.FrameCount).First());
        await vm.ActivePane.LoadTask;
        vm.SelectedSideTab = SidePanelTab.PhantomAnalysis;
        await vm.PhantomAnalysis.WorkTask;
        vm.PhantomAnalysis.SelectedLine = vm.PhantomAnalysis.Lines.FirstOrDefault(l => l.Test is "ct-number:bone" or "piu");
        foreach (var (width, height, name) in new[] { (1920, 1080, "desktop"), (1366, 768, "laptop") })
        {
            var window = new Window { Width = width, Height = height, Content = new DicomViewerView { DataContext = vm } };
            window.Show();
            for (var i = 0; i < 8; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(150);
            }
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame.Save(Path.Combine(folder, $"phantom-analysis {name}.png"), new PngBitmapEncoderOptions());
            window.Close();
        }
    }
}
