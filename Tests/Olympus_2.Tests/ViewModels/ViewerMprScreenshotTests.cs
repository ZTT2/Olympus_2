using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Models.Imaging.Mpr;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Explicit: renders the live MPR of a real CT series to PNG for a visual check (D251). OLYMPUS_MPR_SERIES names the series folder;
/// OLYMPUS_MPR_OUT the output folder. Never runs in the normal suite (it reads a large series from disk).
/// </summary>
public class ViewerMprScreenshotTests
{
    [AvaloniaFact(Explicit = true)]
    public async Task Mpr_of_a_real_series_to_png()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_MPR_SERIES")
            ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\body\cmb_lca_MSB-02936_CAP_thin_CT_C-AP_WITH_1.00";
        var output = Environment.GetEnvironmentVariable("OLYMPUS_MPR_OUT") ?? @"D:\Olympus\Olympus2_DataResources\_agent_tmp_ratic\mpr";
        Directory.CreateDirectory(output);
        using var db = TestDatabase.Create();
        // Simulated series (Sim Rad, the scanner console) open as the app opens them: a read-only viewer.
        var simulated = Environment.GetEnvironmentVariable("OLYMPUS_MPR_SIMULATED") == "1";
        using var vm = simulated ? new DicomViewerViewModel(DicomViewerWindow.SimulatedOptions) : new DicomViewerViewModel();
        if (simulated) await vm.OpenSimulatedAsync(new[] { folder }); else await vm.ImportPathsAsync(new[] { folder });
        if (!simulated) vm.OpenInPane(vm.Series.OrderByDescending(s => s.Series.FrameCount).First(), vm.Panes[0]);
        await vm.Panes[0].LoadTask;
        await vm.OpenMprCommand.ExecuteAsync(null);
        Assert.True(vm.IsMprOpen, vm.StatusText);

        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1600, Height = 1000, Content = view };
        window.Show();
        try
        {
            vm.SelectedRibbonTab = 1;
            foreach (var (name, rot, tilt, slab, mode) in new[]
                     {
                         ("mpr-standard", 0.0, 0.0, 0.0, MprSlabMode.Average),
                         ("mpr-oblique", 25.0, 12.0, 0.0, MprSlabMode.Average),
                         ("mpr-slab-mip", 0.0, 0.0, 20.0, MprSlabMode.Maximum),
                     })
            {
                var s = vm.MprSession!;
                s.Crosshair = s.Crosshair with { RotationDeg = rot, TiltDeg = tilt };
                vm.SelectedMprSlab = vm.MprSlabOptions.Single(o => o.Mm == slab);
                vm.SelectedMprSlabMode = vm.MprSlabModeOptions.Single(o => o.Mode == mode);
                await Task.WhenAll(vm.Panes.Select(p => p.LoadTask));
                for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
                window.CaptureRenderedFrame()!.Save(Path.Combine(output, name + ".png"), new PngBitmapEncoderOptions());
            }
        }
        finally
        {
            window.Close();
        }
    }
}
