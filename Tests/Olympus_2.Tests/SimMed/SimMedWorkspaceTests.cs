using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.SimMed;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.SimMed;

/// <summary>The Sim Med console: workspaces, collapsible bars, the Resus bay, and the console driving the engine.</summary>
public class SimMedWorkspaceTests
{
    private static SimMedViewModel Console()
    {
        var time = new DateTime(2026, 12, 2, 12, 0, 0);
        return new SimMedViewModel(() => time += TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void The_console_opens_on_Run_with_every_bar_open_and_the_bay_closed()
    {
        using var vm = Console();
        Assert.True(vm.IsRun);
        Assert.False(vm.IsPhaseBarCollapsed || vm.IsRailCollapsed || vm.IsScoreCollapsed || vm.IsBayOpen);
        Assert.False(vm.HasScenario);
        Assert.Equal(4, vm.Pumps.Count);
        Assert.Equal(5, vm.FindingGroups.Count);
        Assert.Equal(Comorbidities.All.Count, vm.ComorbidityGroups.Sum(g => g.Items.Count));
    }

    [Fact]
    public void Workspaces_switch_one_at_a_time_and_close_the_bay()
    {
        using var vm = Console();
        vm.ToggleBayCommand.Execute(null);
        Assert.True(vm.IsBayOpen);
        vm.IsAssess = true;
        Assert.Equal(SimMedWorkspace.Assess, vm.Workspace);
        Assert.False(vm.IsRun || vm.IsBayOpen);
        vm.IsRun = false;   // a segment unchecking itself changes nothing
        Assert.True(vm.IsAssess);
        vm.ShowBayItemCommand.Execute(ResusBayItem.BloodValves);
        Assert.True(vm.IsBayOpen && vm.IsBayBloodValves && !vm.IsBayIvPole);
        Assert.Equal("Blood valves under the bed", vm.BayItemTitle);
    }

    [Fact]
    public void The_bars_collapse_and_come_back()
    {
        using var vm = Console();
        vm.TogglePhaseBarCommand.Execute(null);
        vm.ToggleRailCommand.Execute(null);
        vm.ToggleScoreCommand.Execute(null);
        Assert.True(vm.IsPhaseBarCollapsed && vm.IsRailCollapsed && vm.IsScoreCollapsed);
        vm.ToggleRailCommand.Execute(null);
        Assert.False(vm.IsRailCollapsed);
    }

    [Fact]
    public void The_order_bar_previews_runs_and_clears()
    {
        using var vm = Console();
        vm.OrderText = "ketamine 3.5 mg/kg";
        Assert.StartsWith("Ketamine 3.5 mg/kg = 280 mg for 80 kg", vm.OrderPreview);
        Assert.Equal("That is 3.5× the reference dose.", vm.OrderWarning);
        vm.RunOrderCommand.Execute(null);
        Assert.Equal("", vm.OrderText);
        Assert.Single(vm.Physiology.Boluses);
        Assert.Contains(vm.EventLog, e => e.Text.StartsWith("Ketamine 3.5 mg/kg", StringComparison.Ordinal) && e.IsWarning);

        vm.OrderText = "make it better";
        vm.RunOrderCommand.Execute(null);
        Assert.Equal("make it better", vm.OrderText);
    }

    [Fact]
    public void Vitals_from_the_order_bar_reach_the_monitor_and_the_fields()
    {
        using var vm = Console();
        vm.SelectedTransition = VitalsTransition.Instant;
        vm.OrderText = "bp 82/44";
        vm.RunOrderCommand.Execute(null);
        Assert.Equal((82, 44), (vm.Monitor.Target.ArtSystolic, vm.Monitor.Target.ArtDiastolic));
        Assert.Equal(82, vm.ArtSystolic);
        Assert.False(vm.IsDirty);
        Assert.Equal("Custom vitals", vm.ActivePresetText);
    }

    [Fact]
    public void A_pump_row_starts_the_engines_pump_and_shows_its_rate()
    {
        using var vm = Console();
        var a = vm.Pumps[0];
        Assert.Equal("Norepinephrine", a.Drug!.Name);
        Assert.Equal(0.1m, a.Rate);
        a.StartCommand.Execute(null);
        Assert.True(a.IsRunning);
        Assert.Equal("30 mL/h", a.Status);   // 0.1 mcg/kg/min × 80 kg × 60 / 16 mcg/mL
        a.FasterCommand.Execute(null);
        Assert.Equal(0.11, vm.Physiology.Pumps[0].Rate, 9);
        a.StopCommand.Execute(null);
        Assert.False(a.IsRunning);
    }

    [Fact]
    public void Bleeds_get_rows_with_the_controls_that_fit_and_a_tourniquet_is_logged()
    {
        using var vm = Console();
        vm.NewBleedSite = BleedSite.LeftThigh;
        vm.StartBleedCommand.Execute(null);
        var row = Assert.Single(vm.Bleeds);
        Assert.True(vm.HasBleeds && row.IsUncontrolled);
        Assert.Equal(["Direct pressure", "Wound packing", "Tourniquet", "Sutured"], row.Controls.Select(c => c.Name));
        row.Controls.Single(c => c.Name == "Tourniquet").Command.Execute(null);
        Assert.Equal("Tourniquet", row.ControlText);
        Assert.Contains(vm.EventLog, e => e.Text.Contains("valve V1 closed", StringComparison.Ordinal));
        row.Rate = 50;
        Assert.Equal(50, vm.Physiology.Bleeds[0].RateMlPerMin);
    }

    [Fact]
    public void Findings_comorbidities_and_complications_go_both_ways()
    {
        using var vm = Console();
        var pupils = vm.FindingGroups.Single(g => g.Letter == "D").Items.Single(r => r.Info.Key == "pupils");
        pupils.Value = "Left blown";
        Assert.Equal("Left blown", vm.Physiology.Findings["pupils"]);
        pupils.AssessedCommand.Execute(null);
        Assert.Equal("Assessed pupils: Left blown", vm.TeamLog[0].Text);

        var tension = vm.ComplicationRows.Single(c => c.Info.Kind == ComplicationKind.TensionPneumothorax);
        tension.ToggleCommand.Execute(null);
        Assert.True(tension.IsActive);
        Assert.Equal("Absent right", vm.FindingGroups.Single(g => g.Letter == "B").Items.Single(r => r.Info.Key == "breath").Value);

        var cad = vm.ComorbidityGroups.SelectMany(g => g.Items).Single(c => c.Info?.Kind == Comorbidity.CoronaryArteryDisease);
        cad.IsOn = true;
        Assert.True(vm.Physiology.Patient.Has(Comorbidity.CoronaryArteryDisease));
        Assert.Contains("CAD", vm.PatientSummary);
    }

    [Fact]
    public void Starting_a_scenario_fills_the_phase_bar_and_the_review()
    {
        using var vm = Console();
        vm.IsPrepare = true;
        vm.SelectedScenario = BuiltInScenarios.MotorcycleCrash;
        Assert.Equal(5, vm.SelectedScenarioPhases.Count);
        Assert.Equal("Moves on: when tourniquet is done → Haemostasis; after 02:00 → Class III shock",
            "Moves on: " + vm.SelectedScenarioPhases[0].Triggers);
        vm.StartScenarioCommand.Execute(null);
        Assert.True(vm.IsRun && vm.HasScenario);
        Assert.Equal("Phase 1 of 5: Arrival", vm.PhaseText);
        Assert.StartsWith("Moves to Class III shock in 02:00", vm.NextTriggerText);
        Assert.Equal(["Tourniquet", "IV access"], vm.PhaseExpectations.Select(e => e.Action));
        Assert.Equal("Alex Moreno", vm.PatientName);
        Assert.Equal(118, vm.HeartRate);
    }

    [Fact]
    public void A_scheduled_step_shows_as_the_next_step()
    {
        using var vm = Console();
        vm.ScheduleDelay = VitalsTransition.OneMinute;
        vm.AddScheduledStepCommand.Execute(null);
        Assert.Equal("Next: Rhythm: VT with a pulse in 01:00", vm.NextStepText);
        Assert.Single(vm.ScheduledRows);
    }

    [Fact]
    public void A_custom_transition_joins_the_list_and_is_selected()
    {
        using var vm = Console();
        vm.CustomTransitionSeconds = 45;
        vm.UseCustomTransitionCommand.Execute(null);
        Assert.Equal("Over 45 s", vm.SelectedTransition.Name);
        Assert.Contains(vm.SelectedTransition, vm.Transitions);
    }

    /// <summary>
    /// UI check (AGENTS §5): every workspace, the bay, and the bars collapsed, at the default window size in both themes.
    /// Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).
    /// </summary>
    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public void Screenshots_of_the_console(string themeName)
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        using var vm = Console();
        vm.StartScenarioCommand.Execute(null);
        for (var i = 0; i < 90 * 60; i++) vm.Monitor.Advance(1 / 60.0);
        vm.Physiology.RecordAssessed("wounds");
        vm.Physiology.RecordDecision("Activate massive transfusion");
        vm.Pumps[0].StartCommand.Execute(null);
        vm.Physiology.GiveBolus(SimDrugs.Ketamine, 1);
        for (var i = 0; i < 20 * 60; i++) vm.Monitor.Advance(1 / 60.0);
        vm.Tick();

        var window = new Window
        {
            Width = 1536, Height = 864, RequestedThemeVariant = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light,
            Content = new SimMedView { DataContext = vm },
        };
        window.Show();
        void Shot(string name)
        {
            vm.Tick();
            for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            frame!.Save(Path.Combine(folder, $"simmed-{name}-{themeName}.png"), new PngBitmapEncoderOptions());
        }
        foreach (var ws in Enum.GetValues<SimMedWorkspace>())
        {
            vm.Workspace = ws;
            if (ws == SimMedWorkspace.Plan)
            {
                foreach (var view in Enum.GetValues<SimMedPlanView>())
                {
                    vm.PlanView = view;
                    Shot("plan-" + view.ToString().ToLowerInvariant());
                }
            }
            else if (ws == SimMedWorkspace.Imaging)
            {
                Shot("imaging-empty");
                // OLYMPUS_UI_SHOTS_SERIES: a folder of simulated DICOM to show in the Imaging viewer (optional).
                vm.Physiology.OrderImaging(ImagingStudies.Find("ct-head")!);
                if (Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_SERIES") is { Length: > 0 } series && Directory.Exists(series))
                {
                    vm.ShownImagesTitle = "CT head";
                    var open = vm.ImagingViewer.OpenSimulatedAsync([series]);
                    while (!open.IsCompleted) Dispatcher.UIThread.RunJobs();
                    open.GetAwaiter().GetResult();
                }
                Shot("imaging");
            }
            else Shot(ws.ToString().ToLowerInvariant());
        }
        vm.Workspace = SimMedWorkspace.Prepare;
        vm.EditScenarioCommand.Execute(null);
        Shot("prepare-editor");
        vm.OpenLibraryCommand.Execute(null);
        vm.NewDrugCommand.Execute(null);
        Shot("prepare-library");
        vm.CancelEditCommand.Execute(null);
        vm.Workspace = SimMedWorkspace.Run;
        vm.ShowBayItemCommand.Execute(ResusBayItem.BloodValves);
        Shot("bay");
        vm.ShowBayItemCommand.Execute(ResusBayItem.CrashCart);
        Shot("bay-cart");
        vm.IsBayOpen = false;
        vm.TogglePhaseBarCommand.Execute(null);
        vm.ToggleRailCommand.Execute(null);
        vm.ToggleScoreCommand.Execute(null);
        Shot("collapsed");
        vm.TogglePhaseBarCommand.Execute(null);
        vm.ToggleRailCommand.Execute(null);
        vm.ToggleScoreCommand.Execute(null);
        var saved = Olympus_2.Services.UiScaleService.Settings.SimMedPanels.ToList();
        vm.Workspace = SimMedWorkspace.Treat;
        vm.PopOutCommand.Execute(Olympus_2.Models.SimMed.SimMedPanel.Treat);
        Shot("treat-popped");
        var panelWindow = ((SimMedView)window.Content!).PanelWindows[Olympus_2.Models.SimMed.SimMedPanel.Treat];
        panelWindow.Width = 1280;
        panelWindow.Height = 860;
        panelWindow.RequestedThemeVariant = window.RequestedThemeVariant;
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        using (var frame = panelWindow.CaptureRenderedFrame())
            frame!.Save(Path.Combine(folder, $"simmed-treat-window-{themeName}.png"), new PngBitmapEncoderOptions());
        vm.BringBackCommand.Execute(Olympus_2.Models.SimMed.SimMedPanel.Treat);
        Olympus_2.Services.UiScaleService.Settings.SimMedPanels.Clear();
        Olympus_2.Services.UiScaleService.Settings.SimMedPanels.AddRange(saved);
        window.Close();
    }
}
