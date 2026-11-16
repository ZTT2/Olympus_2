using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using Olympus_2.Views;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Workspaces;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// The Teaching notebook laid out headless (step 6.12e): at the laptop size (1366 × 768) the document never scrolls sideways, every
/// sentence and the kernel's name box sit whole inside it, the one viewer is in the image cell with the wheel left to the page, the cells
/// are headings, the outline scrolls to its cells and Focus Image pins the Result cell full-width.
/// </summary>
public class NotebookWorkspaceTests
{
    private static (StudyScreenView View, Window Window) Show(StudyScreenViewModel study, double width, double height)
    {
        var view = new StudyScreenView { DataContext = study };
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        return (view, window);
    }

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    /// <summary>The control's left and right edges in <paramref name="relativeTo"/>'s coordinates.</summary>
    private static (double Left, double Right) Edges(Control control, Visual relativeTo)
    {
        var left = control.TranslatePoint(new Point(0, 0), relativeTo)!.Value.X;
        return (left, left + control.Bounds.Width);
    }

    [AvaloniaTheory]
    [InlineData(1366, 768, SimulatedStudyState.Draft)]
    [InlineData(1366, 768, SimulatedStudyState.Complete)]
    [InlineData(1920, 1080, SimulatedStudyState.Draft)]
    public void The_notebook_fits_the_window_and_the_kernel_name_box_is_unclipped(double width, double height, SimulatedStudyState state)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(state), settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Notebook });
        var (view, window) = Show(study, width, height);
        try
        {
            var notebook = Assert.IsType<NotebookWorkspaceView>(view.WorkspaceView);
            Assert.True(view.Bounds.Width <= window.Width + 0.5 && view.Bounds.Height <= window.Height + 0.5, "the study screen is larger than the window");
            var document = Named<ScrollViewer>(notebook, "Document");
            Assert.True(document.Viewport.Width > 0 && document.Viewport.Height > 0, "the document has no room");
            Assert.True(document.Extent.Width <= document.Viewport.Width + 0.5, $"the document is {document.Extent.Width} wide in a {document.Viewport.Width} viewport");

            // every sentence and token lies inside the document's width
            var page = Named<StackPanel>(notebook, "Page");
            foreach (var sentence in notebook.GetVisualDescendants().OfType<SentenceEditor>().Where(s => s.IsEffectivelyVisible))
            {
                var (left, right) = Edges(sentence, page);
                Assert.True(left >= -0.5 && right <= page.Bounds.Width + 0.5, $"{sentence.Name} runs from {left} to {right} on a {page.Bounds.Width} page");
                foreach (var token in sentence.Tokens.Where(t => t.IsEffectivelyVisible))
                {
                    var (tl, tr) = Edges(token, page);
                    Assert.True(tl >= -0.5 && tr <= page.Bounds.Width + 0.5, $"{sentence.Name}'s {token.Key} token runs past the page");
                }
            }

            // the kernel's name box: whole, wide enough for its text, inside the page
            var nameBox = Named<TextBox>(notebook, "KernelTokenBox");
            Assert.True(nameBox.IsEffectivelyVisible);
            Assert.True(nameBox.Bounds.Width + 0.5 >= nameBox.DesiredSize.Width, $"the name box is {nameBox.Bounds.Width} wide, it wants {nameBox.DesiredSize.Width}");
            var (boxLeft, boxRight) = Edges(nameBox, page);
            Assert.True(boxLeft >= -0.5 && boxRight <= page.Bounds.Width + 0.5, "the kernel name box is clipped");
            Assert.Equal(study.Setup.Kernel, nameBox.Text);

            // the one viewer sits in the image cell, which fills the notebook's visible height; the wheel is left to the page there
            var slot = Named<Decorator>(notebook, StudyScreenView.ViewerSlotName);
            Assert.Same(view.ViewerView, slot.Child);
            // the viewer is the image once there is a reconstruction; until then the preview fills its place (review finding 3 of 6B)
            var preview = Named<Panel>(notebook, "PreviewArea");
            Assert.Equal(!study.ShowsPreviewPane, view.ViewerView!.IsEffectivelyVisible);
            Assert.Equal(study.ShowsPreviewPane, preview.IsEffectivelyVisible);
            var shown = study.ShowsPreviewPane ? (Control)preview : slot;
            Assert.True(shown.Bounds.Height > 0 && shown.Bounds.Width > 0, "the image has no room");
            var imageArea = Named<Panel>(notebook, "ImageArea");
            Assert.True(imageArea.Bounds.Height <= document.Viewport.Height + 0.5, "the image cell is taller than the notebook's view");
            if (!study.ShowsPreviewPane)
            {
                var canvas = view.ViewerView!.GetVisualDescendants().OfType<DicomImageCanvas>().First();
                Assert.False(DicomImageCanvas.WheelStepsSlicesAt(canvas));
            }
            Assert.Equal(state != SimulatedStudyState.Complete, preview.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Cells_are_headings_and_the_outline_scrolls_to_them()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft), settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Notebook });
        var (view, window) = Show(study, 1366, 768);
        try
        {
            var notebook = Assert.IsType<NotebookWorkspaceView>(view.WorkspaceView);
            var cells = notebook.GetVisualDescendants().OfType<NotebookCell>().ToList();
            Assert.Equal(["§1", "§2", "§3", "§4", "§5", "§6", "§7"], cells.Select(c => c.Number));
            Assert.All(cells, c =>
            {
                Assert.Equal(NotebookCell.HeadingLevel, AutomationProperties.GetHeadingLevel(c.Heading));
                Assert.StartsWith(c.Number + " " + c.Kind, AutomationProperties.GetName(c.Heading));
            });

            var document = Named<ScrollViewer>(notebook, "Document");
            Assert.Equal(0, document.Offset.Y);
            // the outline's Ground truth entry is the "show a panel" command: the notebook scrolls to the Ground truth cell
            var entry = Named<StackPanel>(notebook, "Outline").Children.OfType<Button>().Single(b => (string?)b.Tag == "GroundTruthCell");
            Assert.Same(study.ShowSidePanelTabCommand, entry.Command);
            entry.Command!.Execute(entry.CommandParameter);
            Dispatcher.UIThread.RunJobs();
            Assert.True(document.Offset.Y > 0, "the notebook did not scroll to the Ground truth cell");

            // a recipe part (Set-up at a section) brings its sentence back into view
            study.OpenSetupSectionCommand.Execute(StudyStates.PhantomSection);
            Dispatcher.UIThread.RunJobs();
            var phantom = Named<NotebookCell>(notebook, "PhantomCell");
            Assert.True(phantom.TranslatePoint(new Point(0, 0), document)!.Value.Y >= -0.5, "the Phantom cell is not in view");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Focus_Image_pins_the_Result_cell_full_width_and_switching_away_gives_the_viewer_its_wheel_back()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Complete), settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Notebook });
        var (view, window) = Show(study, 1366, 768);
        try
        {
            var notebook = Assert.IsType<NotebookWorkspaceView>(view.WorkspaceView);
            study.ToggleFocusImageCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();

            foreach (var hidden in new[] { "SetupCells", "ReconstructionsCell", "GroundTruthCell", "DetailsCell", "NotesCell", "OutlineMargin", "BrowserColumn" })
                Assert.False(Named<Control>(notebook, hidden).IsEffectivelyVisible, $"{hidden} shows under Focus Image");
            var result = Named<NotebookCell>(notebook, "ResultCell");
            var document = Named<ScrollViewer>(notebook, "Document");
            Assert.True(result.IsEffectivelyVisible);
            Assert.True(result.Bounds.Width >= document.Viewport.Width - Named<StackPanel>(notebook, "Page").Margin.Right - 1, "the Result cell is not full-width");
            Assert.True(document.Extent.Height <= document.Viewport.Height + 1, $"the pinned Result cell does not fit the view (extent {document.Extent.Height:0}, viewport {document.Viewport.Height:0}, image {Named<Panel>(notebook, "ImageArea").Bounds.Height:0})");

            study.ToggleFocusImageCommand.Execute(null);
            study.SwitchWorkspaceCommand.Execute(SimulationLayout.Ribbon);
            Dispatcher.UIThread.RunJobs();
            Assert.True(DicomImageCanvas.WheelStepsSlicesAt(view.ViewerView!.GetVisualDescendants().OfType<DicomImageCanvas>().First()));   // the Ribbon's viewer steps slices with the wheel again
            Assert.IsType<RibbonWorkspaceView>(view.WorkspaceView);
            Assert.IsType<NotebookWorkspaceViewModel>(WorkspaceViewModel.For(SimulationLayout.Notebook, study));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_header_Notes_box_is_hidden_in_the_Notebook_whose_Notes_cell_edits_the_same_notes()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Notebook, AutoPreview = false });
        var (view, window) = Show(study, 1366, 768);
        try
        {
            Assert.False(view.FindControl<ToggleButton>("NotesToggle")!.IsEffectivelyVisible);   // T6: one place for the notes here
            study.IsNotesExpanded = true;
            Dispatcher.UIThread.RunJobs();
            Assert.False(view.FindControl<TextBox>("NotesBox")!.IsEffectivelyVisible);
            Assert.True(Named<TextBox>(view.WorkspaceView!, "NotebookNotesBox").IsEffectivelyVisible);
            study.SwitchWorkspaceCommand.Execute(SimulationLayout.Ribbon);
            Dispatcher.UIThread.RunJobs();
            Assert.True(view.FindControl<ToggleButton>("NotesToggle")!.IsEffectivelyVisible);
            Assert.True(view.FindControl<TextBox>("NotesBox")!.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_slice_slider_under_the_image_follows_and_steps_the_viewers_slice_from_the_keyboard()
    {
        using var db = TestDatabase.Create();
        using var folder = new Olympus_2.Tests.Imaging.TempFolder();
        var series = System.IO.Path.Combine(folder.Path, "sim");
        await Olympus_2.Services.Dicom.DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(series), null, TestContext.Current.CancellationToken);
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Notebook, AutoPreview = false });
        var (view, window) = Show(study, 1366, 768);
        try
        {
            var slider = Named<Slider>(view.WorkspaceView!, "SliceSlider");
            Assert.False(slider.IsEffectivelyVisible);   // nothing to step yet
            await study.Viewer.OpenSimulatedAsync([series]);
            Dispatcher.UIThread.RunJobs();
            var pane = study.Viewer.ActivePane;
            Assert.Equal(3, pane.SliceCount);
            Assert.True(slider.IsEffectivelyVisible);
            Assert.Equal(2, slider.Maximum);
            Assert.Equal(pane.SliceIndex, (int)slider.Value);
            Assert.Equal("Slice", AutomationProperties.GetName(slider));

            // the keyboard: the slider takes the focus and the arrow keys step the viewer's slice
            slider.Focus();
            window.KeyPress(Avalonia.Input.Key.Right, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.ArrowRight, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, pane.SliceIndex);
            Assert.Equal("2 / 3", Named<TextBlock>(view.WorkspaceView!, "SliceText").Text);

            // the viewer's own step moves the slider
            pane.Step(1);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, (int)slider.Value);
        }
        finally { window.Close(); }
    }
}
