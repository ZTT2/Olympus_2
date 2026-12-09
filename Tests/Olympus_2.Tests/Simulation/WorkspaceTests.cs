using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using Olympus_2.Views;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Workspaces;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Simulation;

/// <summary>Workspace plumbing and extras (steps 6.12a, 6.12a3): the Workspace menu, per-user save and restore, the hint, Focus Image, keys, the study browser, Settings.</summary>
public class WorkspaceTests
{
    private static Window Show(Control content)
    {
        var window = TestWindows.Show(content, 1600, 1000);
        return window;
    }

    /// <summary>Signs in as the seeded administrator (settings are saved for the signed-in account) for the rest of the test.</summary>
    private static void SignIn(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = Models.UserManager.GetUsers().First(u => u.Username == "Admin");
    }

    [AvaloniaFact]
    public void A_study_opens_in_the_saved_workspace_and_a_switch_is_saved_for_the_account()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);   // signs out when done
        SignIn(db);
        using (var study = new StudyScreenViewModel(id))
        {
            Assert.IsType<RibbonWorkspaceViewModel>(study.Workspace);
            Assert.Equal("Ribbon console", study.WorkspaceLabel);
            Assert.Equal(["Ribbon console", "Pipeline canvas", "Instrument console", "Teaching notebook"], study.WorkspaceChoices.Select(c => c.Label));
            Assert.True(study.WorkspaceChoices[0].IsCurrent);

            study.IsFocusImage = true;
            study.SwitchWorkspaceCommand.Execute(SimulationLayout.Notebook);
            Assert.IsType<NotebookWorkspaceViewModel>(study.Workspace);
            Assert.Same(study, study.Workspace.Study);
            Assert.True(study.IsFocusImage);   // switching keeps every state
            Assert.True(study.WorkspaceChoices[3].IsCurrent);
            Assert.False(study.WorkspaceChoices[0].IsCurrent);
        }
        Assert.Equal(SimulationLayout.Notebook, UserSimulationSettingsManager.Get().Layout);
        using var again = new StudyScreenViewModel(id);
        Assert.IsType<NotebookWorkspaceViewModel>(again.Workspace);
    }

    [AvaloniaFact]
    public void The_workspace_hint_shows_once_and_is_remembered_when_dismissed()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);   // signs out when done
        SignIn(db);
        using (var study = new StudyScreenViewModel(id))
        {
            Assert.True(study.ShowLayoutHint);
            study.DismissLayoutHintCommand.Execute(null);
            Assert.False(study.ShowLayoutHint);
        }
        Assert.True(UserSimulationSettingsManager.Get().LayoutHintSeen);
        using var again = new StudyScreenViewModel(id);
        Assert.False(again.ShowLayoutHint);
    }

    [AvaloniaFact]
    public void Focus_Image_toggles_and_Esc_only_leaves_it()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        Assert.False(study.ToggleFocusImageCommand.CanExecute(StudyScreenViewModel.LeaveFocusImage));
        study.ToggleFocusImageCommand.Execute(null);
        Assert.True(study.IsFocusImage);
        Assert.False(study.ShowsSideColumns);
        Assert.True(study.ToggleFocusImageCommand.CanExecute(StudyScreenViewModel.LeaveFocusImage));
        study.ToggleFocusImageCommand.Execute(StudyScreenViewModel.LeaveFocusImage);
        Assert.False(study.IsFocusImage);
        Assert.True(study.ShowsSideColumns);
    }

    [AvaloniaTheory]
    [InlineData(SimulationLayout.Ribbon, typeof(RibbonWorkspaceView))]
    [InlineData(SimulationLayout.Pipeline, typeof(PipelineWorkspaceView))]
    [InlineData(SimulationLayout.Instrument, typeof(InstrumentWorkspaceView))]
    [InlineData(SimulationLayout.Notebook, typeof(NotebookWorkspaceView))]
    public void Each_workspace_renders_with_the_viewer_in_its_ViewerSlot(SimulationLayout layout, Type viewType)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Complete),
            settings: UserSimulationSettings.Default with { Layout = layout });
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            Assert.NotNull(window.CaptureRenderedFrame());
            var workspace = view.WorkspaceView!;
            Assert.IsType(viewType, workspace);
            Assert.Same(study.Workspace, workspace.DataContext);
            var slot = workspace.FindControl<Decorator>(StudyScreenView.ViewerSlotName)!;
            Assert.IsType<DicomViewerView>(slot.Child);
            Assert.Same(study.Viewer, slot.Child!.DataContext);
            Assert.Equal(WorkspaceLabelOf(layout), view.FindControl<TextBlock>("WorkspaceLabel")!.Text);
        }
        finally { window.Close(); }
    }

    /// <summary>A real left click in the middle of <paramref name="control"/>.</summary>
    private static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(new Avalonia.Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static string WorkspaceLabelOf(SimulationLayout layout) => SimulationLayouts.LabelOf(layout);

    [AvaloniaFact]
    public void Focus_Image_hides_the_Ribbon_side_columns_and_the_button_follows_it()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            var workspace = (RibbonWorkspaceView)view.WorkspaceView!;
            var browser = workspace.FindControl<Panel>("BrowserColumn")!;
            var side = workspace.FindControl<Panel>("SidePanelColumn")!;
            Assert.True(browser.IsVisible && side.IsVisible);

            var button = view.FindControl<ToggleButton>("FocusImageButton")!;
            Click(window, button);
            Assert.True(study.IsFocusImage);
            Assert.True(button.IsChecked);
            Assert.False(browser.IsVisible || side.IsVisible);

            Click(window, button);
            Assert.False(study.IsFocusImage);
            Assert.False(button.IsChecked);
            Assert.True(browser.IsVisible && side.IsVisible);

            study.ToggleFocusImageCommand.Execute(null);   // Ctrl+Shift+F: the button follows
            Dispatcher.UIThread.RunJobs();
            Assert.True(button.IsChecked);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Ctrl_Shift_L_opens_the_Workspace_menu_and_Ctrl_Shift_F_reaches_Focus_Image_from_the_viewer()
    {
        using var db = TestDatabase.Create();
        // Complete: the viewer is on screen (a Draft shows the preview in its place, review finding 3 of 6B)
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Complete));
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            var canvas = view.GetVisualDescendants().OfType<DicomImageCanvas>().First();
            var tool = study.Viewer.Tool;
            canvas.Focus();
            window.KeyPress(Key.F, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F, "F");
            Dispatcher.UIThread.RunJobs();
            Assert.True(study.IsFocusImage);
            Assert.Equal(tool, study.Viewer.Tool);   // the viewer's tool keys take no modifier

            window.KeyPress(Key.L, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.L, "L");
            Dispatcher.UIThread.RunJobs();
            var flyout = view.FindControl<Button>("WorkspaceButton")!.Flyout!;
            Assert.True(flyout.IsOpen);
            Assert.False(study.ShowLayoutHint);   // opening the menu dismisses the hint
            flyout.Hide();

            // Esc in the viewer is the viewer's (its pointer tool); outside it, Esc leaves Focus Image.
            view.FindControl<Button>("BackButton")!.Focus();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(study.IsFocusImage);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_study_browser_starts_as_a_rail_and_opens_another_study_in_place()
    {
        using var db = TestDatabase.Create();
        var first = SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "First");
        var second = SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "Second");
        using var page = new SimulationViewModel();
        page.Open(first);
        var study = page.OpenStudy!;
        Assert.False(study.IsStudyBrowserExpanded);
        Assert.Equal(["Second", "First"], study.BrowserStudies.Select(r => r.Name));
        Assert.True(study.BrowserStudies.Single(r => r.Name == "First").IsCurrent);

        study.ToggleStudyBrowserCommand.Execute(null);
        Assert.True(study.IsStudyBrowserExpanded);
        study.OpenBrowserStudyCommand.Execute(study.BrowserStudies.Single(r => r.Name == "First"));
        Assert.Same(study, page.OpenStudy);   // the one on screen: nothing happens

        study.OpenBrowserStudyCommand.Execute(study.BrowserStudies.Single(r => r.Name == "Second"));
        Assert.Equal(second, page.OpenStudy!.StudyId);
        Assert.True(study.Viewer.IsDisposed);
    }

    [AvaloniaFact]
    public void Settings_Simulation_saves_the_workspace_studies_open_in()
    {
        using var db = TestDatabase.Create();
        SignIn(db);
        var settings = new SettingsViewModel();
        settings.ShowSection(SettingsViewModel.SimulationSection);
        Assert.True(settings.CanUseSimulation);
        Assert.Equal(SimulationLayout.Ribbon, settings.DefaultWorkspace?.Layout);
        settings.DefaultWorkspace = settings.WorkspaceOptions.Single(o => o.Layout == SimulationLayout.Instrument);
        Assert.Equal(SimulationLayout.Instrument, UserSimulationSettingsManager.Get().Layout);
        Assert.Equal(SimulationLayouts.DescriptionOf(SimulationLayout.Instrument), settings.DefaultWorkspaceDescription);

        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        SignIn(db);
        using var study = new StudyScreenViewModel(id);
        Assert.IsType<InstrumentWorkspaceViewModel>(study.Workspace);
    }

    [AvaloniaFact]
    public void The_Workspace_menu_glyph_draws_every_workspace()
    {
        foreach (var layout in SimulationLayouts.All)
        {
            var regions = WorkspaceGlyph.RegionsOf(layout);
            Assert.NotEmpty(regions);
            Assert.All(regions, r => Assert.True(r.X >= 0 && r.Y >= 0 && r.Right <= 1.0001 && r.Bottom <= 1.0001, $"{layout}: {r}"));
            var glyph = new WorkspaceGlyph { Layout = layout, Width = 64, Height = 32, Foreground = Avalonia.Media.Brushes.Gray };
            var window = Show(glyph);
            try { Assert.NotNull(window.CaptureRenderedFrame()); }
            finally { window.Close(); }
        }
    }
}
