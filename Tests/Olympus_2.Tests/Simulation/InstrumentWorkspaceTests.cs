using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using Olympus_2.Views;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Panels;
using Olympus_2.Views.Simulation.Workspaces;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// The Instrument console workspace (step 6.12d): its arrangement at the laptop size, readouts that change the study's own Set-up, the
/// drawer in the console column's place, Focus Image, and the gantry schematic's ring stepper.
/// </summary>
public class InstrumentWorkspaceTests
{
    /// <summary>The laptop budget of plan §3.2: the image area is at least this share of the window's width and of its height.</summary>
    private const double MinImageWidthShare = 0.45, MinImageHeightShare = 0.55;

    private static (Window Window, StudyScreenView View, InstrumentWorkspaceView Workspace) Show(StudyScreenViewModel study, double width = 1600, double height = 1000)
    {
        var view = new StudyScreenView { DataContext = study };
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view, Assert.IsType<InstrumentWorkspaceView>(view.WorkspaceView));
    }

    /// <summary>The Instrument console's settings; no Auto Preview, so a stepped value never starts a real preview job (a test that clears
    /// the cache in parallel would see it).</summary>
    private static readonly UserSimulationSettings Instrument =
        UserSimulationSettings.Default with { Layout = SimulationLayout.Instrument, LayoutHintSeen = true, AutoPreview = false };

    private static StudyScreenViewModel Open(SimulatedStudyState state) => new(SimulationPageTests.StudyIn(state), settings: Instrument);

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static Rect BoundsIn(Control control, Visual root) =>
        new(control.TranslatePoint(default, root)!.Value, control.Bounds.Size);

    [AvaloniaTheory]
    [InlineData(SimulatedStudyState.Draft)]
    [InlineData(SimulatedStudyState.Complete)]
    public void At_1366_by_768_it_renders_whole_and_the_image_keeps_its_laptop_budget(SimulatedStudyState state)
    {
        using var db = TestDatabase.Create();
        // Complete with its files on this computer (a study whose files are missing adds the shared header's callout)
        using var study = state == SimulatedStudyState.Complete
            ? new StudyScreenViewModel(ReconstructionsTests.CompleteStudy(ReconstructionsTests.FilesHere),
                settings: Instrument)
            : Open(state);
        study.IsNotesExpanded = false;
        var (window, _, workspace) = Show(study, 1366, 768);
        try
        {
            Assert.NotNull(window.CaptureRenderedFrame());
            // nothing of the workspace runs off the window's right edge (the console column is whole)
            var console = BoundsIn(Named<Panel>(workspace, "ConsoleColumn"), window);
            Assert.True(console.Right <= window.Bounds.Width + 0.5, $"the console column ends at {console.Right:0} of {window.Bounds.Width:0}");
            Assert.True(console.Width > 0);
            // the image: the viewer, plus the preview pane while there is no reconstruction
            var viewer = BoundsIn(Named<Decorator>(workspace, StudyScreenView.ViewerSlotName), window);
            var preview = Named<Panel>(workspace, "PreviewColumn");
            var image = preview.IsVisible ? viewer.Union(BoundsIn(preview, window)) : viewer;
            Assert.True(image.Width >= MinImageWidthShare * window.Bounds.Width, $"{state}: the image is {image.Width:0} of {window.Bounds.Width:0} wide");
            string Heights() => string.Join(", ", window.GetVisualDescendants().OfType<Control>()
                .Where(c => c.Name is "StudyHeader" or "StateMessage" or "MissingFilesMessage" or "NotesExpander" or "LayoutHint" or "WorkspaceSlot"
                    or "FilmstripRow" or "JobStrip")
                .Select(c => $"{c.Name} {c.Bounds.Height:0}{(c.IsEffectivelyVisible ? "" : " hidden")}"));
            Assert.True(image.Height >= MinImageHeightShare * window.Bounds.Height, $"{state}: the image is {image.Height:0} of {window.Bounds.Height:0} high; {Heights()}");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_readouts_step_the_studys_own_set_up_and_a_locked_set_up_keeps_its_values()
    {
        using var db = TestDatabase.Create();
        using var draft = Open(SimulatedStudyState.Draft);
        var (window, _, workspace) = Show(draft);
        try
        {
            var kv = Named<ReadoutStepper>(workspace, "KvStepper");
            var before = draft.Setup.Kv.Value;
            Assert.Equal(before, kv.Value);
            Assert.Equal($"Tube voltage: {before:0.###} kV", AutomationProperties.GetName(kv));
            kv.Focus();
            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before - InstrumentWorkspaceViewModel.KvStep, draft.Setup.Kv.Value);   // the Set-up's own field: no copy
            Assert.Contains(draft.RecipeParts, p => p.Text.StartsWith($"{before - InstrumentWorkspaceViewModel.KvStep:0.#} kV", StringComparison.Ordinal));

            var slice = Named<ReadoutStepper>(workspace, "SliceStepper");
            var thickness = draft.Setup.SliceThickness.Value;
            slice.Focus();
            window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Math.Min(thickness + InstrumentWorkspaceViewModel.SliceStep, draft.Setup.SliceThickness.Max), draft.Setup.SliceThickness.Value);
            Assert.Equal(draft.Setup.SliceThickness.Value, Named<GantrySchematic>(workspace, "Gantry").SliceThickness);
        }
        finally { window.Close(); }

        using var done = Open(SimulatedStudyState.Complete);
        (window, _, workspace) = Show(done);
        try
        {
            var mas = Named<ReadoutStepper>(workspace, "MAsStepper");
            var value = done.Setup.MAs.Value;
            Assert.False(mas.CanStep);
            mas.Focus();
            window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(value, done.Setup.MAs.Value);
            Assert.True(Named<Border>(workspace, "SetupLockNote").IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Ground_Truth_and_Details_open_the_drawer_in_the_console_column_and_Close_or_a_recipe_part_gives_it_back()
    {
        using var db = TestDatabase.Create();
        using var study = Open(SimulatedStudyState.Complete);
        study.GroundTruth.ReadVolume = (_, token) =>
        {
            token.WaitHandle.WaitOne();
            throw new OperationCanceledException(token);
        };
        var (window, _, workspace) = Show(study);
        try
        {
            var console = Named<Border>(workspace, "ConsolePanel");
            var drawer = Named<Panel>(workspace, "DrawerPanel");
            Assert.True(console.IsEffectivelyVisible);
            Assert.False(drawer.IsEffectivelyVisible);

            void Click(string name)
            {
                var button = Named<Button>(workspace, name);
                button.Command!.Execute(button.CommandParameter);
                Dispatcher.UIThread.RunJobs();
            }

            Click("ConsoleGroundTruth");
            Assert.True(drawer.IsEffectivelyVisible);
            Assert.False(console.IsEffectivelyVisible);
            Assert.True(Named<GroundTruthPanel>(workspace, "DrawerGroundTruth").IsEffectivelyVisible);
            Assert.False(Named<DetailsPanel>(workspace, "DrawerDetails").IsEffectivelyVisible);
            Assert.True(study.GroundTruth.IsActive);   // the same tab as the Ribbon's side panel: the ground truth is read

            Click("ConsoleDetails");
            Assert.True(Named<DetailsPanel>(workspace, "DrawerDetails").IsEffectivelyVisible);
            Assert.True(Named<RadioButton>(workspace, "DetailsSegment").IsChecked);

            Click("CloseDrawerButton");
            Assert.True(console.IsEffectivelyVisible);
            Assert.False(drawer.IsEffectivelyVisible);

            Click("ConsoleGroundTruth");
            study.OpenSetupSectionCommand.Execute(StudyStates.PhysicsSection);   // a recipe part: Set-up comes back
            Dispatcher.UIThread.RunJobs();
            Assert.True(console.IsEffectivelyVisible);
            Assert.True(Named<InstrumentConsole>(workspace, "Console").ShowSection(StudyStates.PhysicsSection));
            Assert.True(Named<InstrumentConsole>(workspace, "Console").ShowSection(StudyStates.ReconstructionSection));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Focus_Image_hides_the_browser_the_console_column_and_the_filmstrip()
    {
        using var db = TestDatabase.Create();
        using var study = Open(SimulatedStudyState.Complete);
        var (window, _, workspace) = Show(study);
        try
        {
            string[] columns = ["BrowserColumn", "ConsoleColumn", "FilmstripRow"];
            Assert.All(columns, name => Assert.True(Named<Panel>(workspace, name).IsVisible, name));
            study.ToggleFocusImageCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.All(columns, name => Assert.False(Named<Panel>(workspace, name).IsVisible, name));
            Assert.True(Named<Decorator>(workspace, StudyScreenView.ViewerSlotName).Child is DicomViewerView { IsEffectivelyVisible: true });
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_filmstrip_lists_the_reconstructions_and_shares_the_selection()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(ReconstructionsTests.CompleteStudy(ReconstructionsTests.FilesHere),
            settings: Instrument);
        var (window, _, workspace) = Show(study);
        try
        {
            var list = Named<ListBox>(workspace, "FilmstripList");
            for (var i = 0; i < 50 && study.Reconstructions.Count == 0; i++)
            {
                Thread.Sleep(20);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.NotEmpty(study.Reconstructions);
            Assert.Same(study.Reconstructions, list.ItemsSource);
            list.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Assert.Same(study.Reconstructions[0], study.SelectedReconstruction);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_gantry_ring_fills_each_stage_as_it_runs_and_names_the_scan_plane()
    {
        StageStep[] steps = [new("Rasterise", StageStepState.Done), new("Primary", StageStepState.Running, 40), new("Scatter", StageStepState.Pending)];
        Assert.Equal([1.0, 0.4, 0.0], steps.Select(GantrySchematic.FillOf));
        Assert.Equal(1.0, GantrySchematic.FillOf(new StageStep("Noise", StageStepState.Failed)));

        var gantry = new GantrySchematic { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, Steps = steps, ScanPlaneZ = -60, SliceThickness = 5, StateText = "Running 42 %" };
        var window = new Window { Width = 420, Height = 300, Content = gantry };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.CaptureRenderedFrame());
            Assert.Equal(gantry.Bounds.Width * GantrySchematic.AspectRatio, gantry.Bounds.Height, 1);
            Assert.Equal($"Gantry: scan plane at z {-60.0:0.#} mm; Running 42 %", AutomationProperties.GetName(gantry));
            gantry.ScanPlaneZ = double.NaN;
            Assert.Equal("Gantry: scan plane not set; Running 42 %", gantry.Description);
        }
        finally { window.Close(); }
    }
}
