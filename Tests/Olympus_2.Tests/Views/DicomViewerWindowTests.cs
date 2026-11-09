using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Models.Imaging;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using PixelPoint = Avalonia.PixelPoint;

namespace Olympus_2.Tests.Views;

/// <summary>Initial size of the pop-out DICOM Viewer window.</summary>
public class DicomViewerWindowTests
{
    [Fact]
    public void InitialSize_is_80_percent_of_owner_with_a_floor()
    {
        Assert.Equal((1600d, 960d), DicomViewerWindow.InitialSize(new Size(2000, 1200), new PixelSize(3840, 2160), 1));
        Assert.Equal((1000d, 700d), DicomViewerWindow.InitialSize(new Size(800, 600), null, 1));
    }

    [Fact]
    public void InitialSize_never_exceeds_the_screen_working_area()
    {
        // 1280 × 720 screen at 125 % scaling = 1024 × 576 device-independent pixels.
        var (w, h) = DicomViewerWindow.InitialSize(new Size(1300, 700), new PixelSize(1280, 720), 1.25);
        Assert.Equal(1280 / 1.25 * 0.95, w, 3);
        Assert.Equal(720 / 1.25 - 48, h, 3);
    }

    // ------------------------------------------------------------------ side panel window

    [AvaloniaFact]
    public void Pop_out_and_dock_change_the_mode_and_keep_the_view_model()
    {
        var vm = new DicomViewerViewModel();
        vm.PopOutSidePanelCommand.Execute(null);
        Assert.Equal(SidePanelMode.PoppedOut, vm.SidePanelMode);
        vm.DockSidePanelCommand.Execute(null);
        Assert.Equal(SidePanelMode.Docked, vm.SidePanelMode);
        Assert.False(vm.IsDisposed);
        vm.Dispose();
    }

    [AvaloniaFact]
    public void Disposing_the_page_asks_the_side_panel_window_to_close_once()
    {
        var vm = new DicomViewerViewModel();
        var closes = 0;
        vm.SidePanelWindowCloseRequested += (_, _) => closes++;
        vm.PopOutSidePanelCommand.Execute(null);
        vm.Dispose(); vm.Dispose();
        Assert.Equal(1, closes);
        Assert.True(vm.IsDisposed);
    }

    [Fact]
    public void A_window_position_off_screen_is_moved_into_the_working_area()
        => Assert.Equal(new PixelPoint(1120, 0),
            ViewerSidePanelWindow.ClampToWorkingArea(new PixelPoint(3000, -50), new PixelSize(800, 600), new PixelRect(0, 0, 1920, 1040)));

    [AvaloniaFact]
    public void The_side_panel_moves_to_its_window_and_back_and_the_window_never_disposes_the_view_model()
    {
        using var vm = new DicomViewerViewModel();
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        try
        {
            var panel = view.FindControl<ViewerSidePanelView>("SidePanel")!;
            vm.PopOutSidePanelCommand.Execute(null);
            var side = view.SidePanelWindow;
            Assert.NotNull(side);
            Assert.Same(panel, side.SidePanel);
            Assert.False(view.FindControl<Border>("SidePanelHost")!.IsVisible);
            // The series list is in the side panel's Series tab, so it moves to the window with the panel.
            var seriesTab = panel.GetVisualDescendants().OfType<ViewerSeriesTab>().Single();
            Assert.NotNull(seriesTab.FindControl<ListBox>("SeriesList"));
            Assert.Same(side, seriesTab.FindAncestorOfType<ViewerSidePanelWindow>());
            Assert.EndsWith("Side panel", side.Title);

            side.Close();                                        // the window's X
            Assert.Null(view.SidePanelWindow);
            Assert.Equal(SidePanelMode.Docked, vm.SidePanelMode);
            Assert.Same(panel, view.FindControl<Border>("SidePanelHost")!.Child);
            Assert.False(vm.IsDisposed);

            vm.PopOutSidePanelCommand.Execute(null);
            vm.DockSidePanelCommand.Execute(null);                // Dock back
            Assert.Null(view.SidePanelWindow);
            Assert.Same(panel, view.FindControl<Border>("SidePanelHost")!.Child);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Closing_the_hosting_window_while_popped_out_closes_the_side_panel_window_and_disposes_once()
    {
        var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: true, SaveAnnotations: false));
        var closes = 0;
        vm.SidePanelWindowCloseRequested += (_, _) => closes++;
        var host = new DicomViewerWindow { DataContext = vm, Width = 1000, Height = 700 };
        host.Closed += (_, _) => vm.Dispose();                     // as DicomViewerWindow.Show does
        host.Show();
        var view = host.GetVisualDescendants().OfType<DicomViewerView>().Single();
        vm.PopOutSidePanelCommand.Execute(null);
        var side = view.SidePanelWindow!;
        Assert.Same(host, side.Owner);
        var sideClosed = false;
        side.Closed += (_, _) => sideClosed = true;

        host.Close();
        Assert.True(sideClosed);
        Assert.True(vm.IsDisposed);
        Assert.True(closes <= 1);
    }
}
