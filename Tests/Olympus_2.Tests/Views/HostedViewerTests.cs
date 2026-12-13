using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Simulation;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The viewer hosted in a page (step 6.4): <see cref="ViewerHostOptions.InPage"/> hides Pop out, the Compact chrome hides
/// the ribbon and side panel, simulated images open read-only, the ribbon tabs are one shared control, and modified digits
/// and arrows pass through to the page.
/// </summary>
public class HostedViewerTests
{
    private static (Window Window, DicomViewerView View) Show(DicomViewerViewModel vm)
    {
        var view = new DicomViewerView { DataContext = vm };
        var window = TestWindows.Show(view, 1600, 1000);
        return (window, view);
    }

    private static List<Button> PopOutButtons(Control view) =>
        view.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Command is { } c && ReferenceEquals(c, (b.DataContext as DicomViewerViewModel)?.PopOutSidePanelCommand)).ToList();

    [AvaloniaFact]
    public void Existing_hosts_keep_their_options_and_their_pop_out()
    {
        var options = new ViewerHostOptions(ReadOnly: true, SaveAnnotations: false);
        Assert.False(options.InPage);
        Assert.Equal(ViewerChrome.Full, options.Chrome);
        Assert.Equal(options, DicomViewerWindow.SimulatedOptions);
        using var vm = new DicomViewerViewModel(options);
        Assert.True(vm.ShowsPopOut);
        Assert.True(vm.ShowsRibbon);
        Assert.True(vm.ShowsSidePanel);
    }

    [AvaloniaFact]
    public void In_a_page_the_viewer_hides_Pop_out_also_after_a_pop_out_closes_and_hides_the_series_tab()
    {
        using var vm = new DicomViewerViewModel(StudyScreenViewModel.HostedViewerOptions);
        var (window, view) = Show(vm);
        try
        {
            Assert.False(vm.ShowsPopOut);
            Assert.All(PopOutButtons(view), b => Assert.False(b.IsVisible));
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<TabItem>(), t => t.Header as string == "Series" && t.IsVisible);

            // The command does nothing in a page (no side panel window), and Pop out stays hidden after the panel docks again.
            vm.PopOutSidePanelCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Null(view.SidePanelWindow);
            Assert.False(vm.IsSidePanelPoppedOut);
            vm.SidePanelMode = SidePanelMode.PoppedOut;
            vm.SidePanelMode = SidePanelMode.Docked;
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.ShowsPopOut);
            Assert.All(PopOutButtons(view), b => Assert.False(b.IsVisible));
            Assert.True(view.FindControl<Border>("SidePanelHost")!.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_compact_chrome_shows_only_the_panes_and_puts_the_status_over_them()
    {
        using var vm = new DicomViewerViewModel(new ViewerHostOptions(true, false) { InPage = true, Chrome = ViewerChrome.Compact });
        var (window, view) = Show(vm);
        try
        {
            Assert.False(view.FindControl<ViewerRibbonTabs>("RibbonTabs")!.IsEffectivelyVisible);
            Assert.False(view.FindControl<Border>("SidePanelHost")!.IsVisible);
            Assert.True(view.GetVisualDescendants().OfType<DicomImageCanvas>().Single().IsEffectivelyVisible);
            vm.StatusText = "No simulated images to show.";
            Dispatcher.UIThread.RunJobs();
            Assert.True(view.FindControl<Olympus_2.Controls.Banner>("NoticeBanner")!.IsEffectivelyVisible);
            Assert.False(view.FindControl<Olympus_2.Controls.PageHeader>("PageHeader")!.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_ribbon_tabs_are_one_shared_control_whose_names_the_viewer_still_finds()
    {
        using var vm = new DicomViewerViewModel();
        var (window, view) = Show(vm);
        try
        {
            var tabs = view.FindControl<ViewerRibbonTabs>("RibbonTabs")!;
            Assert.Same(tabs.FindControl<TabControl>("Ribbon"), view.FindControl<TabControl>("Ribbon"));
            Assert.Same(tabs.FindControl<ListBox>("ToolList"), view.FindControl<ListBox>("ToolList"));
            Assert.Equal([ViewerRibbonLayout.HomeTab, "Layout", "Image", ViewerRibbonLayout.AnalysisTab],
                view.FindControl<TabControl>("Ribbon")!.Items.OfType<TabItem>().Select(t => t.Header as string));

            // The same control on its own (the Ribbon workspace's View tab) shows the same ribbon for the same view model.
            var standalone = new ViewerRibbonTabs { DataContext = vm };
            var other = new Window { Width = 1600, Height = 300, Content = standalone };
            other.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Same(vm.ToolOptions, standalone.FindControl<ListBox>("ToolList")!.ItemsSource);
            other.Close();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Simulated_images_open_read_only_in_a_hosted_viewer_while_the_page_import_still_refuses_them()
    {
        using var t = new TempFolder();
        var folder = Path.Combine(t.Path, "sim");
        await DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(folder), null, TestContext.Current.CancellationToken);

        using var hosted = new DicomViewerViewModel(StudyScreenViewModel.HostedViewerOptions);
        await hosted.OpenSimulatedAsync([folder]);
        Assert.True(hosted.ActivePane.HasSeries);
        Assert.Equal(3, hosted.ActivePane.Series!.FrameCount);
        Assert.True(hosted.ActivePane.Series.IsSimulated);
        Assert.EndsWith("SIMULATED", hosted.HostTitle);
        Assert.Null(hosted.StatusText);

        using var page = new DicomViewerViewModel();
        await Assert.ThrowsAsync<InvalidOperationException>(() => page.OpenSimulatedAsync([folder]));
        await page.ImportPathsAsync([folder]);
        Assert.Empty(page.Series);
        Assert.Equal(ImportedSeries.SimulatedRefusal, page.StatusText);

        using var editable = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => editable.OpenSimulatedAsync([folder]));

        using var empty = new DicomViewerViewModel(DicomViewerWindow.SimulatedOptions);
        await empty.OpenSimulatedAsync([Directory.CreateDirectory(Path.Combine(t.Path, "nothing-here")).FullName]);
        Assert.Equal(DicomViewerViewModel.NoSimulatedImagesMessage, empty.StatusText);
    }

    [AvaloniaFact]
    public async Task Two_simulated_studies_compare_side_by_side_with_linked_panes_and_a_difference_image_SRD_18()
    {
        using var t = new TempFolder();
        var a = Path.Combine(t.Path, "a");
        var b = Path.Combine(t.Path, "b");
        await DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(a), null, TestContext.Current.CancellationToken);
        await DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(b), null, TestContext.Current.CancellationToken);

        using var hosted = new DicomViewerViewModel(DicomViewerWindow.SimulatedOptions);
        await hosted.CompareSimulatedAsync([a], [b], "FBP", "S3");
        Assert.Equal(2, hosted.Layout);
        Assert.True(hosted.Panes[0].HasSeries);
        Assert.True(hosted.Panes[1].HasSeries);
        Assert.True(hosted.SyncSlices && hosted.SyncWindow && hosted.SyncZoom);
        Assert.Equal(Olympus_2.Models.Imaging.ImageCompareMode.Difference, hosted.Compare.Mode);
        Assert.Contains(hosted.Compare.DifferencePane, hosted.DisplayPanes);
        Assert.Equal(DicomViewerViewModel.StudyCompareTitle("FBP", "S3"), hosted.HostTitle);
    }

    [AvaloniaFact]
    public void Digits_and_arrows_with_a_modifier_pass_through_the_viewer_to_the_page()
    {
        using var vm = new DicomViewerViewModel(StudyScreenViewModel.HostedViewerOptions);
        var (window, view) = Show(vm);
        try
        {
            var canvas = view.GetVisualDescendants().OfType<DicomImageCanvas>().Single();
            // Whether the viewer's tunnelling handler took the key: read where the event starts to bubble, before any
            // handler of the window (keyboard navigation) sees it.
            var handledByViewer = false;
            canvas.AddHandler(InputElement.KeyDownEvent, (_, e) => handledByViewer = e.Handled, RoutingStrategies.Bubble, handledEventsToo: true);
            bool Press(Key key, KeyModifiers modifiers)
            {
                canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = canvas });
                return handledByViewer;
            }

            Assert.False(Press(Key.D1, KeyModifiers.Control));
            Assert.False(Press(Key.D2, KeyModifiers.Meta));
            Assert.False(Press(Key.Up, KeyModifiers.Control));
            Assert.False(Press(Key.PageDown, KeyModifiers.Shift));
            Assert.True(Press(Key.D1, KeyModifiers.None));
            Assert.True(Press(Key.Down, KeyModifiers.None));
        }
        finally { window.Close(); }
    }
}
