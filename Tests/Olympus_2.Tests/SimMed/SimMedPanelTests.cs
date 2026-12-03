using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;
using Olympus_2.Views;
using Olympus_2.Views.SimMed;

namespace Olympus_2.Tests.SimMed;

/// <summary>Pop-out panels (D153): a panel goes to its own window, the console shows Bring back, and the stations come back with the page.</summary>
public class SimMedPanelTests
{
    private static SimMedViewModel Console()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
    }

    [Fact]
    public void A_popped_out_workspace_leaves_bring_back_in_the_console()
    {
        using var vm = Console();
        var requested = new List<SimMedPanel>();
        var closed = new List<SimMedPanel>();
        vm.PanelWindowRequested += (_, p) => requested.Add(p);
        vm.PanelWindowCloseRequested += (_, p) => closed.Add(p);

        vm.PopOutCommand.Execute(SimMedPanel.Treat);
        vm.Workspace = SimMedWorkspace.Treat;
        Assert.Equal([SimMedPanel.Treat], requested);
        Assert.True(vm.IsTreatOut && vm.IsWorkspaceOut);
        Assert.False(vm.ShowTreatHere);
        Assert.Equal("Treat is in its own window.", vm.WorkspaceOutText);
        Assert.Equal("1", vm.PoppedOutText);

        vm.Workspace = SimMedWorkspace.Run;
        Assert.False(vm.IsWorkspaceOut);
        Assert.True(vm.ShowRunHere);

        vm.Workspace = SimMedWorkspace.Treat;
        vm.BringBackWorkspaceCommand.Execute(null);
        Assert.Equal([SimMedPanel.Treat], closed);
        Assert.False(vm.IsTreatOut);
        Assert.True(vm.ShowTreatHere);
        Assert.False(vm.HasPoppedOut);
    }

    [Fact]
    public void With_the_bay_out_the_bay_button_brings_its_window_forward()
    {
        using var vm = Console();
        var requested = new List<SimMedPanel>();
        vm.PanelWindowRequested += (_, p) => requested.Add(p);
        vm.ToggleBayCommand.Execute(null);
        Assert.True(vm.ShowBayHere);

        vm.PopOutCommand.Execute(SimMedPanel.Bay);
        Assert.False(vm.IsBayOpen);
        vm.ShowBayItemCommand.Execute(ResusBayItem.BloodValves);
        vm.ToggleBayCommand.Execute(null);

        Assert.Equal([SimMedPanel.Bay, SimMedPanel.Bay, SimMedPanel.Bay], requested);
        Assert.False(vm.ShowBayHere);
        Assert.Equal(ResusBayItem.BloodValves, vm.BayItem);
    }

    [Fact]
    public void A_panel_goes_back_to_its_screen_else_to_a_free_one()
    {
        var a = new PixelRect(0, 0, 2560, 1440);
        var b = new PixelRect(2560, 0, 1920, 1080);
        var c = new PixelRect(4480, 0, 1920, 1080);
        IReadOnlyList<PixelRect> screens = [a, b, c];

        Assert.Equal(c, SimMedPanelWindow.ChooseScreen(screens, [a, b], null));
        Assert.Equal(b, SimMedPanelWindow.ChooseScreen(screens, [a, b], new PixelPoint(2560, 0)));        // its screen, even with the monitor on it
        Assert.Equal(c, SimMedPanelWindow.ChooseScreen(screens, [a, b], new PixelPoint(9999, 0)));        // that screen is gone
        Assert.Null(SimMedPanelWindow.ChooseScreen(screens, [a, b, c], null));
        Assert.Null(SimMedPanelWindow.ChooseScreen([], [], null));
    }

    [AvaloniaFact]
    public void Panel_windows_open_close_and_come_back_with_the_page()
    {
        var saved = UiScaleService.Settings.SimMedPanels.ToList();
        UiScaleService.Settings.SimMedPanels.Clear();
        using var vm = Console();
        var view = new SimMedView { DataContext = vm };
        var window = new Window { Width = 1536, Height = 864, Content = view };
        try
        {
            window.Show();
            HeadlessSettle.Window(window);

            vm.PopOutCommand.Execute(SimMedPanel.Treat);
            vm.PopOutCommand.Execute(SimMedPanel.Rail);
            Assert.IsType<SimMedTreatView>(view.PanelWindows[SimMedPanel.Treat].PanelHost.Content);
            Assert.IsType<SimMedRail>(view.PanelWindows[SimMedPanel.Rail].PanelHost.Content);
            Assert.Same(vm, view.PanelWindows[SimMedPanel.Treat].DataContext);
            Assert.Equal("Sim Med · Treat", view.PanelWindows[SimMedPanel.Treat].Title);
            Assert.Equal(2, UiScaleService.Settings.SimMedPanels.Count);

            // Closing a window brings its panel back and forgets it.
            view.PanelWindows[SimMedPanel.Treat].Close();
            Assert.False(vm.IsTreatOut);
            Assert.DoesNotContain(UiScaleService.Settings.SimMedPanels, p => p.Panel == SimMedPanel.Treat);

            // Leaving the page closes the rail's window but remembers it; coming back opens it again.
            window.Content = null;
            HeadlessSettle.Window(window);
            Assert.Empty(view.PanelWindows);
            Assert.False(vm.IsRailOut);
            Assert.Contains(UiScaleService.Settings.SimMedPanels, p => p.Panel == SimMedPanel.Rail);
            window.Content = view;
            HeadlessSettle.Window(window);
            Assert.True(vm.IsRailOut);
            Assert.True(view.PanelWindows.ContainsKey(SimMedPanel.Rail));

            vm.BringBackCommand.Execute(SimMedPanel.Rail);
            Assert.Empty(view.PanelWindows);
            Assert.Empty(UiScaleService.Settings.SimMedPanels);
        }
        finally
        {
            window.Close();
            UiScaleService.Settings.SimMedPanels.Clear();
            UiScaleService.Settings.SimMedPanels.AddRange(saved);
        }
    }
}
