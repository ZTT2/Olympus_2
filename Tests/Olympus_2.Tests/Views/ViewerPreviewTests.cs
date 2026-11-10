using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

public class ViewerPreviewTests
{
    /// <summary>
    ///     Eyeball check: set OLYMPUS_PAGE_PREVIEW to an output folder and run this test to save .png files of the
    ///     DICOM Viewer in several states and both themes. Skipped otherwise.
    /// </summary>
    [AvaloniaFact]
    public async Task Preview_png_of_the_viewer()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_PAGE_PREVIEW");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_PAGE_PREVIEW to an output folder to run this eyeball check.");
        Directory.CreateDirectory(folder);

        var current = UiScaleService.Settings.Theme;
        try
        {
            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme);

                await State($"{theme} Viewer 1 Series tab", 2200, 1300, _ => Task.CompletedTask);
                await State($"{theme} Viewer 2 Four panes", 2200, 1300, FourPanes);
                await State($"{theme} Viewer 3 Crowded", 2200, 1300, async vm =>
                {
                    var pane = vm.Panes[0];
                    var corners = new (double X, double Y)[]
                    {
                        (100, 100), (120, 100), (140, 110), (110, 130), (130, 130), (150, 125), (120, 150), (140, 150),
                    };
                    foreach (var (x, y) in corners)
                    {
                        pane.BeginShape(ViewerTool.Ellipse, new PixelPoint(x, y));
                        pane.EndShape(new PixelPoint(x + 30, y + 30));
                    }

                    vm.SelectedSideTab = SidePanelTab.Measurements;
                    await Settle(vm);
                });
                await State($"{theme} Viewer 4 Header summary", 2200, 1300, async vm =>
                {
                    vm.SelectedSideTab = SidePanelTab.Header;
                    await Settle(vm);
                });
                await State($"{theme} Viewer 5 Tag list", 2200, 1300, async vm =>
                {
                    vm.SelectedSideTab = SidePanelTab.Header;
                    vm.ShowAllTags = true;
                    await vm.HeaderTask;
                    await Settle(vm);
                });
                await State($"{theme} Viewer 6 Narrow", 720, 600, FourPanes);
            }
        }
        finally
        {
            ThemeService.Apply(current);
        }

        // Builds a fresh view model with two series (A and B, 4 slices each), lets the state change it, then saves a PNG.
        async Task State(string name, int width, int height, Func<DicomViewerViewModel, Task> change)
        {
            using var t = new TempFolder();
            SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 4, size: 256, seriesDescription: "Head 5 mm");
            SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "b"), 4, size: 256, seriesDescription: "ACR low contrast");
            using var vm = new DicomViewerViewModel();
            await vm.ImportPathsAsync(new[] { t.Path });
            var a = vm.Series.Single(s => s.Title.Contains("Head 5 mm"));
            vm.OpenInPane(a, vm.Panes[0]);
            vm.SelectedSideTab = SidePanelTab.Series;
            await Settle(vm);

            await change(vm);

            var view = new DicomViewerView { DataContext = vm };
            Save(view, width, height, name, () => Settle(vm).GetAwaiter().GetResult());
        }

        async Task FourPanes(DicomViewerViewModel vm)
        {
            var a = vm.Series.Single(s => s.Title.Contains("Head 5 mm"));
            var b = vm.Series.Single(s => s.Title.Contains("ACR low contrast"));
            vm.Layout = 4;
            vm.OpenInPane(a, vm.Panes[0]);
            vm.OpenInPane(b, vm.Panes[1]);
            vm.OpenInPane(a, vm.Panes[2]);
            vm.OpenInPane(b, vm.Panes[3]);
            await Settle(vm);
            vm.ActivePane = vm.Panes[0];

            var pane = vm.Panes[0];
            pane.BeginShape(ViewerTool.Distance, new PixelPoint(40, 40));
            pane.EndShape(new PixelPoint(140, 60));
            pane.BeginShape(ViewerTool.Ellipse, new PixelPoint(60, 100));
            pane.EndShape(new PixelPoint(120, 160));
            pane.BeginShape(ViewerTool.Profile, new PixelPoint(30, 200));
            pane.EndShape(new PixelPoint(220, 210));
            pane.BeginShape(ViewerTool.Probe, new PixelPoint(200, 60));
            pane.EndShape(new PixelPoint(200, 60));
            pane.BeginShape(ViewerTool.Angle, new PixelPoint(150, 150));
            pane.EndShape(new PixelPoint(180, 180));
            pane.BeginShape(ViewerTool.Angle, new PixelPoint(180, 180));
            pane.EndShape(new PixelPoint(210, 150));

            vm.SelectedSideTab = SidePanelTab.Measurements;
            await Settle(vm);
        }

        static async Task Settle(DicomViewerViewModel vm)
        {
            await Task.WhenAll(vm.Panes.Select(p => p.LoadTask));
            Dispatcher.UIThread.RunJobs();
        }

        void Save(Control content, int width, int height, string name, Action beforeCapture)
        {
            var window = new Window { Width = width, Height = height, Content = content };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            beforeCapture();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
            window.Close();
        }
    }
}
