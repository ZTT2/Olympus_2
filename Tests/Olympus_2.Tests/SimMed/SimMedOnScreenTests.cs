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

/// <summary>SMD-04: the console builds a workspace the first time it shows and refreshes hidden workspaces' rows when they show.</summary>
public class SimMedOnScreenTests
{
    private static SimMedViewModel Console()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new SimMedViewModel(() => time += TimeSpan.FromSeconds(0.25));
    }

    [AvaloniaFact]
    public void A_workspace_is_built_when_it_first_shows_and_kept()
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
            var hosts = view.GetVisualDescendants().OfType<SimMedWorkspaceHost>().ToDictionary(h => h.Workspace);
            Assert.Equal(6, hosts.Count);
            Assert.True(hosts[SimMedWorkspace.Run].IsBuilt);
            Assert.All(hosts.Values.Where(h => h.Workspace != SimMedWorkspace.Run), h => Assert.False(h.IsBuilt));
            var run = hosts[SimMedWorkspace.Run].Child;

            vm.Workspace = SimMedWorkspace.Treat;
            HeadlessSettle.Window(window);
            Assert.IsType<SimMedTreatView>(hosts[SimMedWorkspace.Treat].Child);

            vm.Workspace = SimMedWorkspace.Run;
            HeadlessSettle.Window(window);
            Assert.Same(run, hosts[SimMedWorkspace.Run].Child);
            Assert.False(hosts[SimMedWorkspace.Plan].IsBuilt);
        }
        finally
        {
            window.Close();
            UiScaleService.Settings.SimMedPanels.Clear();
            UiScaleService.Settings.SimMedPanels.AddRange(saved);
        }
    }

    [Fact]
    public void Plans_scheduled_rows_wait_while_hidden_and_catch_up_when_Plan_shows()
    {
        using var vm = Console();
        vm.ScheduleDelay = VitalsTransition.OneMinute;
        vm.AddScheduledStepCommand.Execute(null);
        Assert.Single(vm.ScheduledRows);

        vm.Physiology.CancelScheduled(vm.Physiology.Scheduled[0]);
        vm.TickOnScreen();
        Assert.Equal("Nothing scheduled", vm.NextStepText);
        Assert.Single(vm.ScheduledRows);   // Plan is hidden: its rows wait

        vm.IsPlan = true;
        Assert.Empty(vm.ScheduledRows);
    }

    [Fact]
    public void The_full_tick_refreshes_hidden_rows_too()
    {
        using var vm = Console();
        vm.ScheduleDelay = VitalsTransition.OneMinute;
        vm.AddScheduledStepCommand.Execute(null);
        vm.Physiology.CancelScheduled(vm.Physiology.Scheduled[0]);
        vm.Tick();
        Assert.Empty(vm.ScheduledRows);
    }
}
