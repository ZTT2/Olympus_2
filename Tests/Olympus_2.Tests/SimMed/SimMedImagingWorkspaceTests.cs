using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;
using Olympus_2.Views;
using Olympus_2.Views.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>The Imaging workspace (D183): orders beside one embedded read-only viewer, in the console or its own window.</summary>
public class SimMedImagingWorkspaceTests
{
    private static SimMedViewModel Console()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
    }

    [Fact]
    public void Imaging_is_a_workspace_that_pops_out()
    {
        using var vm = Console();
        Assert.False(vm.HasImagingOrders || vm.HasShownImages);
        vm.IsImaging = true;
        Assert.Equal(SimMedWorkspace.Imaging, vm.Workspace);
        Assert.True(vm.ShowImagingHere);
        Assert.Contains(SimMedPanel.Imaging, vm.PopOutChoices);

        vm.PopOutCommand.Execute(SimMedPanel.Imaging);
        Assert.False(vm.ShowImagingHere);
        Assert.Equal(SimMedPanel.Imaging, vm.WorkspaceOut);
        Assert.Equal("Imaging is in its own window.", vm.WorkspaceOutText);
    }

    [AvaloniaFact]
    public void The_viewer_is_read_only_and_hosted_in_the_page()
    {
        using var vm = Console();
        var viewer = vm.ImagingViewer;
        Assert.Same(viewer, vm.ImagingViewer);
        Assert.True(viewer.IsReadOnly && viewer.IsHosted);
        Assert.Equal(SimMedViewModel.NoImagesShownText, viewer.EmptyPaneText);
    }

    [AvaloniaFact]
    public void One_viewer_view_moves_between_the_console_and_the_Imaging_window()
    {
        var saved = UiScaleService.Settings.SimMedPanels.ToList();
        UiScaleService.Settings.SimMedPanels.Clear();
        using var vm = Console();
        var view = new SimMedView { DataContext = vm };
        var window = new Window { Width = 1536, Height = 864, Content = view };
        try
        {
            window.Show();
            vm.Workspace = SimMedWorkspace.Imaging;
            HeadlessSettle.Window(window);
            var console = view.GetVisualDescendants().OfType<SimMedImagingView>().Single();
            var viewer = Assert.IsType<DicomViewerView>(console.ViewerView);
            Assert.Same(vm.ImagingViewer, viewer.DataContext);

            vm.PopOutCommand.Execute(SimMedPanel.Imaging);
            HeadlessSettle.Window(window);
            var popped = Assert.IsType<SimMedImagingView>(view.PanelWindows[SimMedPanel.Imaging].PanelHost.Content);
            Assert.Same(viewer, popped.ViewerView);
            Assert.Null(console.ViewerView);

            view.PanelWindows[SimMedPanel.Imaging].Close();
            HeadlessSettle.Window(window);
            Assert.False(vm.IsImagingOut);
            Assert.Same(viewer, console.ViewerView);
        }
        finally
        {
            window.Close();
            UiScaleService.Settings.SimMedPanels.Clear();
            UiScaleService.Settings.SimMedPanels.AddRange(saved);
        }
    }
}
