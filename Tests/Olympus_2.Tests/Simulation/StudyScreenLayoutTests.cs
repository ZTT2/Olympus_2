using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using Olympus_2.Views;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Panels;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// The study screen's layout render test (step 6.10c with the Siemens-kernels amendment and review finding 2 of 6B): every built workspace
/// rendered headless at the laptop's and the desktop's logical sizes (1366 × 768 and 1920 × 1080 at scale 1, 2277 × 1280 and 2560 × 1440
/// at the app's clamped 0.6 and 0.75 scales), in every state: the image (the viewer, or the preview in its place while there is no
/// reconstruction, review finding 3) keeps at least 45 % of the width and 55 % of the height measured on screen (the Pipeline canvas and
/// the Teaching notebook in Focus Image, plan 6.10c), no text is smaller than Caption or cut off, the Primary, Cancel, Preview Image and ⋯
/// are on screen and take the click, at most one Primary per panel, text contrast at least 4.5:1 (dark and light), and the KernelPicker
/// is whole where a workspace shows it whole, its decode line on at most two lines.
/// </summary>
public partial class StudyScreenLayoutTests
{
    /// <summary>The image's share of the window, at least (plan 6.10c): 45 % of the width and 55 % of the height.</summary>
    private const double MinImageWidthShare = 0.45, MinImageHeightShare = 0.55;

    /// <summary>
    /// The logical sizes of plan 6.10c: the laptop screen (1366 × 768) at scale 1 and at the app's clamped 0.6 scale (2277 × 1280), and the
    /// desktop screen (1920 × 1080) at scale 1 and at its 0.75 scale (2560 × 1440).
    /// </summary>
    public static IReadOnlyList<(double Width, double Height)> Sizes { get; } = [(1366, 768), (2277, 1280), (1920, 1080), (2560, 1440)];

    public static TheoryData<SimulationLayout, SimulatedStudyState, double, double> Cases()
    {
        var data = new TheoryData<SimulationLayout, SimulatedStudyState, double, double>();
        foreach (var layout in LayoutParityTests.BuiltLayouts)
        foreach (var state in Enum.GetValues<SimulatedStudyState>())
        foreach (var (width, height) in Sizes)
            data.Add(layout, state, width, height);
        return data;
    }

    public static TheoryData<SimulationLayout, SimulatedStudyState, double, double> CasesOf(int part, int parts)
    {
        var data = new TheoryData<SimulationLayout, SimulatedStudyState, double, double>();
        foreach (var row in TestParts.Of(Cases(), part, parts)) data.Add(row);
        return data;
    }

    private static UserSimulationSettings Settings(SimulationLayout layout) =>
        UserSimulationSettings.Default with { Layout = layout, AutoPreview = false, LayoutHintSeen = true };

    /// <summary>A study in <paramref name="state"/> (Complete with its files here), on screen in <paramref name="layout"/>; Running with its job's stepper at Scatter.</summary>
    private static (StudyScreenViewModel Study, StudyScreenView View, Window Window) Open(SimulationLayout layout, SimulatedStudyState state, double width, double height,
        Avalonia.Styling.ThemeVariant? theme = null)
    {
        var id = state == SimulatedStudyState.Complete ? ReconstructionsTests.CompleteStudy(ReconstructionsTests.FilesHere) : SimulationPageTests.StudyIn(state);
        var study = new StudyScreenViewModel(id, settings: Settings(layout));
        study.GroundTruth.ReadVolume = (_, token) =>
        {
            token.WaitHandle.WaitOne();
            throw new OperationCanceledException(token);
        };
        if (state == SimulatedStudyState.Running) study.StageSteps = StudyScreenViewModel.StepsFor("scatter", 0.5);
        var view = new StudyScreenView { DataContext = study };
        var window = new Window { Width = width, Height = height, Content = view };
        if (theme is not null) window.RequestedThemeVariant = theme;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        return (study, view, window);
    }

    private static Rect BoundsIn(Control control, Visual root) => new(control.TranslatePoint(default, root)!.Value, control.Bounds.Size);

    /// <summary>The part of <paramref name="control"/> that is on screen: inside the window and inside every scroll viewer around it.</summary>
    private static Rect OnScreen(Control control, Window window)
    {
        var rect = BoundsIn(control, window).Intersect(new Rect(window.Bounds.Size));
        foreach (var scroll in control.GetVisualAncestors().OfType<ScrollViewer>())
            rect = rect.Intersect(new Rect(scroll.TranslatePoint(default, window)!.Value, scroll.Viewport));
        return rect;
    }

    [AvaloniaTheory]
    [MemberData(nameof(CasesOf), 1, 3)]
    public Task The_image_keeps_its_budget_the_shared_commands_take_the_click_and_no_text_is_too_small_or_cut_off_part_1_of_3(SimulationLayout layout, SimulatedStudyState state, double width, double height) => ImageCommandsAndText(layout, state, width, height);

    [AvaloniaTheory]
    [MemberData(nameof(CasesOf), 2, 3)]
    public Task The_image_keeps_its_budget_the_shared_commands_take_the_click_and_no_text_is_too_small_or_cut_off_part_2_of_3(SimulationLayout layout, SimulatedStudyState state, double width, double height) => ImageCommandsAndText(layout, state, width, height);

    [AvaloniaTheory]
    [MemberData(nameof(CasesOf), 3, 3)]
    public Task The_image_keeps_its_budget_the_shared_commands_take_the_click_and_no_text_is_too_small_or_cut_off_part_3_of_3(SimulationLayout layout, SimulatedStudyState state, double width, double height) => ImageCommandsAndText(layout, state, width, height);

    private static async Task ImageCommandsAndText(SimulationLayout layout, SimulatedStudyState state, double width, double height)
    {
        using var db = TestDatabase.Create();
        var (study, view, window) = Open(layout, state, width, height);
        using (study)
        try
        {
            await StudyPreviewTests.PumpUntil(() => study.HasSetup, "the set-up did not load");
            if (state == SimulatedStudyState.Running) study.Job = RunningJob(study);
            Dispatcher.UIThread.RunJobs();
            Assert.IsType(LayoutParityTests.ViewOf(layout), view.WorkspaceView);
            Assert.Equal(state == SimulatedStudyState.Running, study.ShowsJobStrip);
            Assert.NotNull(window.CaptureRenderedFrame());
            var where = $"{layout} {state} at {width:0} × {height:0}";
            AssertTextWholeAndReadable(window, where);
            AssertSharedCommandsTakeTheClick(view, study, window, where);
            AssertAtMostOnePrimaryPerPanel(window, where);

            // the Pipeline canvas and the Teaching notebook give the image its budget in Focus Image (plan 6.10c)
            if (layout is SimulationLayout.Pipeline or SimulationLayout.Notebook)
            {
                study.ToggleFocusImageCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                Dispatcher.UIThread.RunJobs();
            }
            // the image: the viewer, or the preview in its place while there is no reconstruction (never an empty viewer beside it)
            var workspace = view.WorkspaceView!;
            var slot = workspace.FindControl<Decorator>(StudyScreenView.ViewerSlotName)!;
            var preview = workspace.FindControl<Panel>("PreviewArea")!;
            Assert.Equal(study.ShowsPreviewPane, preview.IsEffectivelyVisible);
            Assert.Equal(!study.ShowsPreviewPane, slot.IsEffectivelyVisible);
            Assert.Equal(state is not SimulatedStudyState.Complete, study.ShowsPreviewPane);
            var image = OnScreen(study.ShowsPreviewPane ? preview : slot, window);
            string Parts() => string.Join(", ", window.GetVisualDescendants().OfType<Control>()
                .Where(c => c.IsEffectivelyVisible && c.Name is "StudyHeader" or "StateMessage" or "MissingFilesMessage" or "NotesBox" or "LayoutHint"
                    or "WorkspaceSlot" or "FilmstripRow" or "StripBorder" or "ViewerToolsBar" or "GraphPanel" or "Drawer" or "ResultCell" or "SliceRow")
                .Select(c => $"{c.Name} {c.Bounds.Height:0}"));
            Assert.True(image.Width >= MinImageWidthShare * width, $"{layout} {state} at {width:0} × {height:0}: the image is {image.Width:0} wide; {Parts()}");
            Assert.True(image.Height >= MinImageHeightShare * height, $"{layout} {state} at {width:0} × {height:0}: the image is {image.Height:0} high; {Parts()}");
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// Every visible text outside the image (the viewer draws its own) is at least Caption (16), button labels apart (the shared button
    /// theme's size), and not cut: a line that does not wrap fits its box, and a trimmed one has a tooltip with the whole text.
    /// </summary>
    private static void AssertTextWholeAndReadable(Window window, string where)
    {
        Assert.True(Application.Current!.TryGetResource("FontSizeCaption", null, out var caption));
        var minimum = Assert.IsType<double>(caption);
        foreach (var text in window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)
                     && t.Bounds.Width > 0 && t.FindAncestorOfType<DicomViewerView>() is null))
        {
            // (a button's label and a control template's text, such as a field's label, keep the shared theme's size app-wide: not this
            // screen's to change)
            if (text.FindAncestorOfType<Button>() is null && text.TemplatedParent is null)
                Assert.True(text.FontSize >= minimum - 0.01, $"{where}: \"{text.Text}\" is {text.FontSize:0.#} px, under Caption {minimum:0}");
            var lines = text.TextLayout.TextLines;
            var trimmed = lines.Any(l => l.HasCollapsed);
            if (trimmed)
                Assert.True(ToolTip.GetTip(text) is not null || ToolTip.GetTip(text.FindAncestorOfType<Control>()!) is not null,
                    $"{where}: \"{text.Text}\" is trimmed with no tooltip");
            else if (text.TextWrapping == TextWrapping.NoWrap)
                Assert.True(text.TextLayout.WidthIncludingTrailingWhitespace <= text.Bounds.Width + 1 || text.TextLayout.Width <= text.Bounds.Width + 1,
                    $"{where}: \"{text.Text}\" needs {text.TextLayout.Width:0} px in a {text.Bounds.Width:0} px box");
        }
    }

    public static TheoryData<SimulationLayout, double, double> PickerCases()
    {
        var data = new TheoryData<SimulationLayout, double, double>();
        foreach (var layout in LayoutParityTests.BuiltLayouts)
        foreach (var (width, height) in Sizes)
            data.Add(layout, width, height);
        return data;
    }

    /// <summary>
    /// Where each workspace shows the whole KernelPicker in Draft (the Ribbon's and the Instrument console's Set-up, the Pipeline's
    /// Reconstruct inspector, the Notebook's kernel tray): every part of it inside the picker and the picker inside its scroll viewer
    /// across, and the decode line on at most two lines (Siemens-kernels amendment).
    /// </summary>
    [AvaloniaTheory]
    [MemberData(nameof(PickerCases))]
    public async Task The_KernelPicker_is_whole_where_it_is_shown_whole_and_its_decode_line_takes_at_most_two_lines(SimulationLayout layout, double width, double height)
    {
        using var db = TestDatabase.Create();
        var (study, view, window) = Open(layout, SimulatedStudyState.Draft, width, height);
        using (study)
        try
        {
            await StudyPreviewTests.PumpUntil(() => study.HasSetup, "the set-up did not load");
            Flyout? flyout = null;
            switch (view.WorkspaceView!.DataContext)
            {
                case InstrumentWorkspaceViewModel:
                    // the console's kernel readout opens the whole KernelPicker in a flyout (one named click)
                    var readout = view.WorkspaceView!.GetVisualDescendants().OfType<Olympus_2.Controls.ReadoutStepper>().Single(s => s.Name == "KernelStepper")
                        .GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ReadoutButton");
                    flyout = Assert.IsType<Flyout>(readout.Flyout);
                    flyout.ShowAt(readout);
                    break;
                case PipelineWorkspaceViewModel pipeline:
                    pipeline.SelectedNode = pipeline.Nodes.Single(n => n.Stage == PipelineStage.Reconstruct);
                    pipeline.IsInspectorOpen = true;
                    break;
                case NotebookWorkspaceViewModel notebook:
                    notebook.IsKernelTrayOpen = true;
                    break;
                default:
                    study.SelectedSidePanelTab = 0;   // Set-up
                    break;
            }
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();
            List<KernelPicker> pickers = flyout is not null ? [Assert.IsType<KernelPicker>(((flyout.Content as Border)?.Child as ScrollViewer)?.Content)]
                : view.WorkspaceView!.GetVisualDescendants().OfType<KernelPicker>().Where(p => p.IsEffectivelyVisible).ToList();
            Assert.True(pickers.Count == 1, $"{layout}: {pickers.Count} KernelPickers shown");
            var picker = pickers[0];
            picker.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            var where = $"{layout} at {width:0} × {height:0}";

            if (picker.FindAncestorOfType<ScrollViewer>() is { } scroll)
            {
                var left = picker.TranslatePoint(default, scroll)!.Value.X;
                Assert.True(left >= -0.5 && left + picker.Bounds.Width <= scroll.Viewport.Width + 0.5,
                    $"{where}: the KernelPicker spans {left:0}–{left + picker.Bounds.Width:0} in a {scroll.Viewport.Width:0} wide scroll viewer");
            }
            if (flyout is null)
            {
                var pickerRight = picker.TranslatePoint(default, window)!.Value.X + picker.Bounds.Width;
                Assert.True(pickerRight <= width + 0.5, $"{where}: the KernelPicker ends at {pickerRight:0} of {width:0}");
            }
            foreach (var part in picker.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0
                         && c is not Avalonia.Controls.Primitives.Popup && (c.FindAncestorOfType<ScrollViewer>() is not { } inner || !picker.IsVisualAncestorOf(inner))))
            {
                var x = part.TranslatePoint(default, picker)!.Value.X;
                Assert.True(x >= -0.5 && x + part.Bounds.Width <= picker.Bounds.Width + 0.5,
                    $"{where}: {part.GetType().Name} {part.Name} spans {x:0}–{x + part.Bounds.Width:0} in a {picker.Bounds.Width:0} wide KernelPicker");
            }
            var decode = new[] { "DecodeLine1", "DecodeLine2" }.Select(name => picker.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == name))
                .Where(t => t.IsEffectivelyVisible).ToList();
            var lines = decode.Sum(t => t.TextLayout.TextLines.Count);
            Assert.True(lines is >= 1 and <= 2, $"{where}: the decode line takes {lines} lines: " + string.Join(" / ", decode.Select(t => t.Text)));
            flyout?.Hide();
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// The Pipeline inspector (lead check W1): beside the image and the drawer at the canvas's full height under the graph (the drawer
    /// sits under the image only), its scroll viewer ends inside the window, and the Reconstruct node's KernelPicker is whole across and reachable with
    /// the inspector's own scroll bar, never cut off by the window. (The Siemens-style picker is taller than the inspector at both sizes,
    /// so it scrolls at 2277 × 1280 too.)
    /// </summary>
    [AvaloniaTheory]
    [InlineData(2277.0, 1280.0)]
    [InlineData(1366.0, 768.0)]
    public async Task The_Pipeline_inspector_runs_the_full_height_and_scrolls_to_the_whole_KernelPicker(double width, double height)
    {
        using var db = TestDatabase.Create();
        var (study, view, window) = Open(SimulationLayout.Pipeline, SimulatedStudyState.Draft, width, height);
        using (study)
        try
        {
            await StudyPreviewTests.PumpUntil(() => study.HasSetup, "the set-up did not load");
            var pipeline = Assert.IsType<PipelineWorkspaceViewModel>(view.WorkspaceView!.DataContext);
            pipeline.SelectedNode = pipeline.Nodes.Single(n => n.Stage == PipelineStage.Reconstruct);
            pipeline.IsInspectorOpen = true;
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();
            var where = $"Pipeline at {width:0} × {height:0}";
            var workspace = view.WorkspaceView!;
            var column = BoundsIn(workspace.GetVisualDescendants().OfType<Panel>().Single(c => c.Name == "InspectorColumn"), window);
            var drawer = BoundsIn(workspace.GetVisualDescendants().OfType<Border>().Single(c => c.Name == "Drawer"), window);
            var graph = BoundsIn(workspace.GetVisualDescendants().OfType<Border>().Single(c => c.Name == "GraphPanel"), window);
            var canvas = BoundsIn(workspace.GetVisualDescendants().OfType<Grid>().Single(c => c.Name == "ImageAndDrawer"), window);
            Assert.True(column.Top >= graph.Bottom - 0.5 && column.Top <= canvas.Top + 1, $"{where}: the inspector starts at {column.Top:0}, not beside the image ({canvas.Top:0})");
            Assert.True(column.Bottom >= drawer.Bottom - 1, $"{where}: the inspector ends at {column.Bottom:0}, above the drawer's bottom {drawer.Bottom:0}");
            Assert.True(drawer.Right <= column.Left + 0.5, $"{where}: the drawer ({drawer.Left:0}–{drawer.Right:0}) runs under the inspector ({column.Left:0})");

            var scroll = workspace.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "InspectorScroll");
            var viewportTop = scroll.TranslatePoint(default, window)!.Value.Y;
            Assert.True(viewportTop + scroll.Viewport.Height <= height + 0.5, $"{where}: the inspector's scroll viewer ends at {viewportTop + scroll.Viewport.Height:0} of {height:0}");
            var picker = workspace.GetVisualDescendants().OfType<KernelPicker>().Single(p => p.IsEffectivelyVisible);
            var top = picker.TranslatePoint(default, scroll)!.Value.Y + scroll.Offset.Y;
            var bottom = top + picker.Bounds.Height;
            Assert.True(top >= -0.5 && bottom <= scroll.Extent.Height + 0.5,
                $"{where}: the KernelPicker spans {top:0}–{bottom:0} outside the inspector's extent {scroll.Extent.Height:0}");
            if (bottom > scroll.Viewport.Height + 0.5)
                Assert.True(scroll.Extent.Height > scroll.Viewport.Height + 0.5 && scroll.VerticalScrollBarVisibility != Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                    $"{where}: the KernelPicker ({top:0}–{bottom:0}) runs past the {scroll.Viewport.Height:0} high inspector with no scrolling");
            var left = picker.TranslatePoint(default, scroll)!.Value.X;
            Assert.True(left >= -0.5 && left + picker.Bounds.Width <= scroll.Viewport.Width + 0.5,
                $"{where}: the KernelPicker spans {left:0}–{left + picker.Bounds.Width:0} in a {scroll.Viewport.Width:0} wide inspector");
        }
        finally { window.Close(); }
    }

    /// <summary>The acquired study's lock note in the Pipeline inspector wraps inside the inspector (lead check W1), never runs past it.</summary>
    [AvaloniaTheory]
    [InlineData(2277.0, 1280.0)]
    [InlineData(1366.0, 768.0)]
    public void The_Pipeline_inspector_wraps_the_acquired_banner(double width, double height)
    {
        using var db = TestDatabase.Create();
        var (study, view, window) = Open(SimulationLayout.Pipeline, SimulatedStudyState.Complete, width, height);
        using (study)
        try
        {
            var pipeline = Assert.IsType<PipelineWorkspaceViewModel>(view.WorkspaceView!.DataContext);
            pipeline.SelectedNode = pipeline.Nodes.Single(n => n.Stage == PipelineStage.Technique);
            pipeline.IsInspectorOpen = true;
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();
            var workspace = view.WorkspaceView!;
            var scroll = workspace.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "InspectorScroll");
            var text = workspace.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LockText");
            Assert.True(text.IsEffectivelyVisible, "the lock note is not shown for an acquired study");
            var left = text.TranslatePoint(default, scroll)!.Value.X;
            Assert.True(left >= -0.5 && left + text.Bounds.Width <= scroll.Viewport.Width + 0.5,
                $"\"{text.Text}\" spans {left:0}–{left + text.Bounds.Width:0} in a {scroll.Viewport.Width:0} wide inspector");
            Assert.True(text.TextLayout.Width <= text.Bounds.Width + 1, $"\"{text.Text}\" needs {text.TextLayout.Width:0} px in a {text.Bounds.Width:0} px box");
        }
        finally { window.Close(); }
    }
}
