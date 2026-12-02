using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.SimMed;

/// <summary>The Sim Med instructor console and the patient monitor window it opens.</summary>
public class SimMedConsoleTests
{
    private static readonly PatientVitals Normal = PatientPresets.NormalAdult.Vitals;

    // ------------------------------------------------------------------ console

    [Fact]
    public void The_console_starts_on_the_normal_adult_with_nothing_to_apply()
    {
        using var vm = new SimMedViewModel();
        Assert.Equal(80, vm.HeartRate);
        Assert.Equal(37.0m, vm.Temperature);
        Assert.False(vm.IsDirty);
        Assert.Equal("Normal Adult", vm.ActivePresetText);
        Assert.Same(VitalsTransition.HalfMinute, vm.SelectedTransition);
        Assert.Equal(Normal, vm.Monitor.Current);
    }

    [Fact]
    public void A_preset_fills_the_fields_and_starts_the_transition()
    {
        using var vm = new SimMedViewModel();
        var hypoxia = PatientPresets.All.Single(p => p.Name == "Hypoxia");
        vm.ApplyPresetCommand.Execute(hypoxia);
        Assert.Equal(84, vm.SpO2);
        Assert.False(vm.IsDirty);
        Assert.Equal(hypoxia.Vitals, vm.Monitor.Target);
        Assert.True(vm.Monitor.IsInTransition);
        Assert.Equal("Hypoxia", vm.ActivePresetText);
    }

    [Fact]
    public void An_instant_preset_shows_at_once()
    {
        using var vm = new SimMedViewModel { SelectedTransition = VitalsTransition.Instant };
        vm.ApplyPresetCommand.Execute(PatientPresets.All.Single(p => p.Name == "Bradycardia"));
        Assert.Equal(42, vm.Monitor.Shown.HeartRate);
    }

    [Fact]
    public void Editing_marks_the_fields_dirty_and_Apply_sends_them_as_custom_vitals()
    {
        using var vm = new SimMedViewModel { SelectedTransition = VitalsTransition.Instant };
        vm.HeartRate = 150;
        vm.Temperature = 39.4m;
        Assert.True(vm.IsDirty);
        vm.ApplyCommand.Execute(null);
        Assert.False(vm.IsDirty);
        Assert.Equal(150, vm.Monitor.Current.HeartRate);
        Assert.Equal(39.4, vm.Monitor.Current.Temperature);
        Assert.Equal("Custom vitals", vm.ActivePresetText);
    }

    [Theory]
    [InlineData("art")]
    [InlineData("nibp")]
    [InlineData("blank")]
    public void Apply_refuses_impossible_vitals_and_leaves_the_monitor_alone(string problem)
    {
        using var vm = new SimMedViewModel { SelectedTransition = VitalsTransition.Instant };
        switch (problem)
        {
            case "art": vm.ArtDiastolic = 130; break;
            case "nibp": vm.NibpDiastolic = 120; break;
            default: vm.SpO2 = null; break;
        }
        vm.ApplyCommand.Execute(null);
        Assert.NotNull(vm.ValidationMessage);
        Assert.True(vm.IsDirty);
        Assert.Equal(Normal, vm.Monitor.Current);

        vm.RevertCommand.Execute(null);
        Assert.Null(vm.ValidationMessage);
        Assert.False(vm.IsDirty);
        Assert.Null(vm.Validate());
    }

    [Fact]
    public void Cycle_NIBP_takes_a_cuff_reading_of_the_applied_vitals()
    {
        using var vm = new SimMedViewModel { SelectedTransition = VitalsTransition.Instant };
        vm.NibpSystolic = 90;
        vm.NibpDiastolic = 60;
        vm.ApplyCommand.Execute(null);
        Assert.Equal("120/80", vm.Monitor.NibpText);
        vm.CycleNibpCommand.Execute(null);
        Assert.Equal("90/60", vm.Monitor.NibpText);
        Assert.Equal("(70)", vm.Monitor.NibpMeanText);
    }

    [Fact]
    public void Show_Monitor_asks_for_the_window_and_disposing_asks_it_to_close_once()
    {
        var vm = new SimMedViewModel();
        int shows = 0, closes = 0;
        vm.MonitorWindowRequested += (_, _) => shows++;
        vm.MonitorWindowCloseRequested += (_, _) => closes++;
        vm.ShowMonitorCommand.Execute(null);
        vm.Dispose();
        vm.Dispose();
        vm.ShowMonitorCommand.Execute(null);
        Assert.Equal(1, shows);
        Assert.Equal(1, closes);
        Assert.True(vm.IsDisposed);
    }

    // ------------------------------------------------------------------ patient monitor window

    [Fact]
    public void The_monitor_goes_to_a_screen_other_than_the_main_window_s()
    {
        var left = new PixelRect(0, 0, 2560, 1440);
        var right = new PixelRect(2560, 0, 1920, 1080);
        Assert.Equal(right, PatientMonitorWindow.ChooseScreen([left, right], left));
        Assert.Equal(left, PatientMonitorWindow.ChooseScreen([left, right], right));
        Assert.Null(PatientMonitorWindow.ChooseScreen([left], left));
        Assert.Null(PatientMonitorWindow.ChooseScreen([left, right], null));
    }

    [AvaloniaFact]
    public void Opening_the_page_opens_the_monitor_and_leaving_it_closes_the_monitor()
    {
        using var vm = new SimMedViewModel();
        var view = new SimMedView { DataContext = vm };
        var host = TestWindows.Show(view, 1600, 1000);
        try
        {
            var monitor = Assert.IsType<PatientMonitorWindow>(view.MonitorWindow);
            Assert.True(monitor.IsVisible);
            Assert.True(vm.IsMonitorOpen);
            Assert.Same(vm, monitor.DataContext);

            host.Content = null;   // the shell shows another page
            Dispatcher.UIThread.RunJobs();
            Assert.Null(view.MonitorWindow);
            Assert.False(monitor.IsVisible);
            Assert.False(vm.IsMonitorOpen);
        }
        finally
        {
            host.Close();
        }
    }

    [AvaloniaFact]
    public void A_closed_monitor_comes_back_on_Show_Monitor_and_disposing_the_page_closes_it()
    {
        var vm = new SimMedViewModel();
        var view = new SimMedView { DataContext = vm };
        var host = TestWindows.Show(view, 1600, 1000);
        try
        {
            view.MonitorWindow!.Close();
            Assert.Null(view.MonitorWindow);
            Assert.False(vm.IsMonitorOpen);

            vm.ShowMonitorCommand.Execute(null);
            var again = Assert.IsType<PatientMonitorWindow>(view.MonitorWindow);

            vm.Dispose();
            Assert.False(again.IsVisible);
            Assert.Null(view.MonitorWindow);
        }
        finally
        {
            host.Close();
        }
    }

    [AvaloniaFact]
    public void The_monitor_closes_with_the_main_window()
    {
        using var vm = new SimMedViewModel();
        var view = new SimMedView { DataContext = vm };
        var host = TestWindows.Show(view, 1600, 1000);
        var monitor = view.MonitorWindow!;
        host.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(monitor.IsVisible);
    }

    [AvaloniaFact]
    public void The_monitor_follows_the_window_standard_and_draws_seven_traces_in_the_monitor_colours()
    {
        using var vm = new SimMedViewModel();
        var host = TestWindows.Show(new TextBlock(), 800, 600);
        var monitor = PatientMonitorWindow.Show(host, vm);
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.IsAssignableFrom<ShadUI.Window>(monitor);
            Assert.NotNull(monitor.Icon);
            var scaleHost = monitor.FindControl<LayoutTransformControl>("ScaleHost");
            var transform = Assert.IsType<ScaleTransform>(scaleHost!.LayoutTransform);
            Assert.Equal(UiScaleService.CurrentScale, transform.ScaleX, 6);

            var traces = monitor.GetVisualDescendants().OfType<WaveformTrace>().ToList();
            Assert.Equal(7, traces.Count);   // six, and V1 shown on request
            Assert.All(traces, t => Assert.NotNull(t.Buffer));
            Assert.All(traces, t => Assert.NotNull(t.Stroke));
            Assert.Equal(7, traces.Select(t => t.Buffer).Distinct().Count());

            var black = Assert.IsAssignableFrom<ISolidColorBrush>(monitor.Background);
            Assert.Equal(Colors.Black, black.Color);

            monitor.SetFullScreen(true);
            Assert.True(monitor.IsFullScreen);
            monitor.SetFullScreen(false);
            Assert.False(monitor.IsFullScreen);
        }
        finally
        {
            monitor.Close();
            host.Close();
        }
    }

    [Theory]
    [InlineData(-1024, 0, 1024, 768, 1.0)]
    [InlineData(1920, 0, 3840, 2160, 1.5)]
    public void Before_going_full_screen_the_monitor_lies_wholly_on_its_screen(int x, int y, int w, int h, double scaling)
    {
        var bounds = new PixelRect(x, y, w, h);
        var (position, width, height) = PatientMonitorWindow.InsideScreen(bounds, scaling);
        var size = new PixelSize((int)(width * scaling), (int)(height * scaling));
        Assert.True(bounds.Contains(new PixelRect(position, size)), $"{position} {size} outside {bounds}");
    }

    [Fact]
    public void An_arrest_may_have_no_pressure_and_fields_round_as_shown()
    {
        using var vm = new SimMedViewModel { SelectedTransition = VitalsTransition.Instant };
        vm.HeartRate = 79.6m;
        vm.ArtSystolic = 0;
        vm.ArtDiastolic = 0;
        Assert.Null(vm.Validate());
        vm.ApplyCommand.Execute(null);
        Assert.Equal(80, vm.Monitor.Current.HeartRate);
        Assert.Equal((0, 0), (vm.Monitor.Current.ArtSystolic, vm.Monitor.Current.ArtDiastolic));
        vm.ArtDiastolic = 10;
        Assert.NotNull(vm.Validate());
    }

    // ------------------------------------------------------------------ trace drawing

    [Fact]
    public void The_erased_gap_starts_at_the_sweep_cursor_and_wraps()
    {
        Assert.True(WaveformTrace.InGap(10, 10, 5, 100));
        Assert.True(WaveformTrace.InGap(14, 10, 5, 100));
        Assert.False(WaveformTrace.InGap(15, 10, 5, 100));
        Assert.False(WaveformTrace.InGap(9, 10, 5, 100));
        Assert.True(WaveformTrace.InGap(1, 98, 5, 100));
        Assert.False(WaveformTrace.InGap(3, 98, 5, 100));
    }

    [Fact]
    public void Trace_values_map_into_the_height_with_the_maximum_at_the_top()
    {
        Assert.Equal(100, WaveformTrace.Y(0, 0, 200, 100));
        Assert.Equal(0, WaveformTrace.Y(200, 0, 200, 100));
        Assert.Equal(40, WaveformTrace.Y(120, 0, 200, 100));
        Assert.Equal(0, WaveformTrace.Y(500, 0, 200, 100));
        Assert.Equal(50, WaveformTrace.Y(1, 5, 5, 100));
    }

    [AvaloniaFact]
    public void A_trace_renders_a_half_filled_and_a_wrapped_buffer()
    {
        var buffer = new SweepBuffer(500);
        var trace = new WaveformTrace { Buffer = buffer, Stroke = Brushes.Lime, Minimum = -1, Maximum = 1, ShowScaleLines = true };
        var host = TestWindows.Show(trace, 600, 120);
        try
        {
            for (var i = 0; i < 250; i++) buffer.Add(Math.Sin(i / 10.0));
            trace.InvalidateVisual();
            Dispatcher.UIThread.RunJobs();
            for (var i = 0; i < 600; i++) buffer.Add(Math.Sin(i / 10.0));
            trace.InvalidateVisual();
            Dispatcher.UIThread.RunJobs();
            Assert.True(trace.Bounds.Width > 0);
        }
        finally
        {
            host.Close();
        }
    }
}
