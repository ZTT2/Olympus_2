using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views;
using Olympus_2.Views.Simulation;
using Olympus.Simulation.Physics.Ct;
using ShadUI;
using static Olympus_2.Tests.Simulation.SimulationDefinitionManagerTests;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>The Simulation page and its study screen shell (steps 6.1, 6.1b): tabs, Open and Back, the shared header by state.</summary>
public class SimulationPageTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static T As<T>(Func<T> action)
    {
        GlobalConfig.currentUser = Pat;
        try { return action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    /// <summary>A study in <paramref name="state"/>, moved there through the manager as the app does.</summary>
    internal static int StudyIn(SimulatedStudyState state, string name = "ACR CT 120 kV") => As(() =>
    {
        var id = SimulationManager.CreateStudy(Study(name));
        if (state == SimulatedStudyState.Draft) return id;
        SimulationManager.Acquire(id, by: GlobalConfig.currentUser);
        if (state == SimulatedStudyState.Complete) SimulationManager.Complete(id, rawBytes: 10, fingerprintJson: "{}", durationSeconds: 1, by: GlobalConfig.currentUser);
        if (state == SimulatedStudyState.Failed) SimulationManager.Fail(id, "The scatter stage ran out of memory.", by: GlobalConfig.currentUser);
        if (state == SimulatedStudyState.Interrupted) SimulationManager.InterruptRunning();
        return id;
    });

    private static Window Show(Control content, ThemeVariant? variant = null)
    {
        var window = new Window { Width = 1600, Height = 1000, Content = content, RequestedThemeVariant = variant ?? ThemeVariant.Dark };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void The_page_opens_on_Studies_and_lists_the_simulated_studies()
    {
        using var db = TestDatabase.Create();
        StudyIn(SimulatedStudyState.Draft, "First");
        StudyIn(SimulatedStudyState.Draft, "Second");
        using var page = As(() => new SimulationViewModel());

        Assert.Equal(ApplicationPageNames.Simulation, page.PageName);
        Assert.Equal(SimulationViewModel.StudiesTab, page.SelectedTab);
        Assert.Equal(["Second", "First"], page.Studies.Studies.Select(s => s.Name));
        Assert.Equal("2 studies", page.Studies.StudySummary);
        Assert.False(page.Studies.HasNoStudies);
        Assert.False(page.Studies.OpenCommand.CanExecute(null));
        Assert.Equal("acr-ct-464@1 · generic-ct-64@1", page.Studies.Studies[0].Detail);
        Assert.Equal("Draft", page.Studies.Studies[0].Chip.Label);
    }

    [AvaloniaFact]
    public void Open_shows_the_study_full_width_and_Back_returns_to_Studies_with_it_selected()
    {
        using var db = TestDatabase.Create();
        var id = StudyIn(SimulatedStudyState.Draft);
        using var page = As(() => new SimulationViewModel());
        page.SelectedTab = SimulationViewModel.PhantomsTab;
        page.Studies.SelectedStudy = page.Studies.Studies.Single();

        page.Studies.OpenCommand.Execute(null);
        var study = page.OpenStudy!;
        Assert.True(page.IsStudyOpen);
        Assert.Equal(id, study.StudyId);
        Assert.Equal("ACR CT 120 kV", study.Name);

        study.BackCommand.Execute(null);
        Assert.False(page.IsStudyOpen);
        Assert.True(study.Viewer.IsDisposed);
        Assert.Equal(SimulationViewModel.StudiesTab, page.SelectedTab);
        Assert.Equal(id, page.Studies.SelectedStudy?.Id);
    }

    [AvaloniaFact]
    public void Ctrl_number_shows_a_tab_and_leaves_an_open_study()
    {
        using var db = TestDatabase.Create();
        StudyIn(SimulatedStudyState.Draft);
        using var page = As(() => new SimulationViewModel());
        page.ShowTabCommand.Execute("2");
        Assert.Equal(SimulationViewModel.UnitsTab, page.SelectedTab);
        page.ShowTabCommand.Execute("7");
        Assert.Equal(SimulationViewModel.UnitsTab, page.SelectedTab);
        page.ShowTabCommand.Execute("3");
        Assert.Equal(SimulationViewModel.ScannerTab, page.SelectedTab);
        Assert.NotEmpty(page.Scanner.Worklist);

        page.Studies.SelectedStudy = page.Studies.Studies.Single();
        page.Studies.OpenCommand.Execute(null);
        page.ShowTabCommand.Execute("1");
        Assert.False(page.IsStudyOpen);
        Assert.Equal(SimulationViewModel.PhantomsTab, page.SelectedTab);
    }

    [AvaloniaFact]
    public void Leaving_the_page_disposes_the_open_study_and_its_viewer()
    {
        using var db = TestDatabase.Create();
        StudyIn(SimulatedStudyState.Draft);
        var page = As(() => new SimulationViewModel());
        page.Studies.SelectedStudy = page.Studies.Studies.Single();
        page.Studies.OpenCommand.Execute(null);
        var viewer = page.OpenStudy!.Viewer;

        page.Dispose();
        Assert.True(viewer.IsDisposed);
        Assert.Null(page.OpenStudy);
    }

    [AvaloniaTheory]
    [InlineData(SimulatedStudyState.Draft, "Draft", "Acquire", false)]
    [InlineData(SimulatedStudyState.Running, "Running", "", false)]
    [InlineData(SimulatedStudyState.Complete, "Complete", "Export DICOM…", false)]
    [InlineData(SimulatedStudyState.Failed, "Failed", "Retry", true)]
    [InlineData(SimulatedStudyState.Interrupted, "Interrupted", "Acquire Again", true)]
    public void The_header_shows_the_state_chip_and_the_Primary_of_the_state(SimulatedStudyState state, string chip, string primary, bool message)
    {
        using var db = TestDatabase.Create();
        var id = StudyIn(state);
        using var study = new StudyScreenViewModel(id);

        Assert.Equal(state, study.State);
        Assert.Equal(chip, study.Chip.Label);
        Assert.Equal(primary, study.PrimaryLabel);
        Assert.Equal(primary.Length > 0, study.HasPrimary);
        Assert.Equal(primary.Length > 0, study.RunPrimaryCommand.CanExecute(null));
        Assert.Equal(message, study.HasMessage);
        Assert.Equal(["acr-ct-464@1", "generic-ct-64@1", "120 kV", "200 mAs", "Realistic"], study.RecipeParts.Select(p => p.Text));

        var queued = 0;
        study.EnqueueAcquisition = (_, _, _) => ++queued;
        StudyPrimary? asked = primary.Length > 0 ? StudyStates.PrimaryFor(state) : null;
        study.RunPrimaryCommand.Execute(null);
        // Acquire, Retry and Acquire Again queue the acquisition (step 6.6a); Export DICOM… does not.
        Assert.Equal(asked is StudyPrimary.Acquire or StudyPrimary.Retry or StudyPrimary.AcquireAgain ? 1 : 0, queued);
    }

    [AvaloniaFact]
    public void A_study_deleted_meanwhile_says_so_and_offers_no_Primary()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(4242);
        Assert.True(study.IsMissing);
        Assert.False(study.HasPrimary);
        Assert.Equal("Study not found", study.Name);
    }

    [AvaloniaFact]
    public void A_recipe_part_opens_its_set_up_section_and_Focus_Image_toggles()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(StudyIn(SimulatedStudyState.Draft));
        study.OpenSetupSectionCommand.Execute(study.RecipeParts[1].Section);
        Assert.Equal(StudyStates.UnitSection, study.RequestedSetupSection);
        study.ToggleFocusImageCommand.Execute(null);
        Assert.True(study.IsFocusImage);
    }

    [AvaloniaTheory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void The_study_screen_renders_the_shared_header_and_hosts_the_viewer_in_its_WorkspaceSlot(string variant)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(StudyIn(SimulatedStudyState.Failed));
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view, variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        try
        {
            Assert.NotNull(window.CaptureRenderedFrame());
            Assert.True(view.FindControl<Button>("BackButton")!.IsEffectivelyVisible);
            Assert.Equal("ACR CT 120 kV", view.FindControl<TextBlock>("StudyName")!.Text);
            Assert.Contains("Fail", view.FindControl<Border>("StateChip")!.Classes);
            Assert.Contains("Info", view.FindControl<Border>("SimulatedChip")!.Classes);
            Assert.Equal(5, view.FindControl<ItemsControl>("RecipeLine")!.GetVisualDescendants().OfType<Button>().Count(b => b.Classes.Contains("RecipePart")));
            Assert.Equal("Retry", view.FindControl<Button>("PrimaryButton")!.Content);
            Assert.True(view.FindControl<Border>("StateMessage")!.IsEffectivelyVisible);
            Assert.True(view.FindControl<ToggleButton>("FocusImageButton")!.IsEffectivelyVisible);
            Assert.True(view.FindControl<Button>("WorkspaceButton")!.IsEffectivelyVisible);
            Assert.True(view.FindControl<Button>("MoreButton")!.IsEffectivelyVisible);   // the study actions (6.9b)
            Assert.Equal(["Reconstruct…", "Open in DICOM Viewer", "Rename", "Duplicate", "Delete"], study.MoreEntries.Select(e => e.Header));

            var viewer = view.FindControl<Border>("WorkspaceSlot")!.GetVisualDescendants().OfType<DicomViewerView>().Single();
            Assert.Same(study.Viewer, viewer.DataContext);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_page_view_switches_between_the_tabs_and_the_study_screen()
    {
        using var db = TestDatabase.Create();
        StudyIn(SimulatedStudyState.Complete);   // the viewer shows (a Draft shows the preview in its place)
        using var page = As(() => new SimulationViewModel());
        var view = new SimulationView { DataContext = page };
        var window = Show(view);
        try
        {
            Assert.Equal(SimulationViewModel.Lead, view.FindControl<TextBlock>("PageLead")!.Text);
            var tabs = view.FindControl<TabControl>("Tabs")!;
            Assert.Equal(["Studies", "Phantoms", "Simulated Units", "Scanner"], tabs.Items.OfType<TabItem>().Select(t => t.Header as string));
            Assert.True(view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "StudyList").IsEffectivelyVisible);

            page.Studies.SelectedStudy = page.Studies.Studies.Single();
            page.Studies.OpenCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(view.FindControl<Grid>("ListScreen")!.IsVisible);
            Assert.Single(view.FindControl<ContentControl>("StudyHost")!.GetVisualDescendants().OfType<StudyScreenView>());

            // Ctrl+1 from the hosted viewer's pane reaches the page: the viewer's own keys act only without a modifier.
            var canvas = view.GetVisualDescendants().OfType<DicomImageCanvas>().First();
            canvas.Focus();
            window.KeyPress(Key.D1, RawInputModifiers.Control, PhysicalKey.Digit1, "1");
            Dispatcher.UIThread.RunJobs();
            Assert.False(page.IsStudyOpen);
            Assert.Equal(SimulationViewModel.StudiesTab, page.SelectedTab);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void Physicists_and_administrators_open_Simulation_and_clients_cannot()
    {
        using var db = TestDatabase.Create();
        foreach (var (level, opens) in new[] { (AccessLevels.Administrator, true), (AccessLevels.Physicist, true), (AccessLevels.Client, false) })
        {
            GlobalConfig.currentUser = new User { Username = "u" + level, FirstName = "U", AccessLevel = level, Role = "Test" };
            try
            {
                var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
                home.GoToSimulationCommand.Execute(null);
                Assert.Equal(opens, home.CurrentPageName == ApplicationPageNames.Simulation);
                if (opens) Assert.Equal("Sim Rad", home.ViewTitleName);
            }
            finally { GlobalConfig.currentUser = null; }
        }
    }

    /// <summary>Regression: Reconstruct… on the study screen threw "Custom dialog with ReconstructViewModel is not registered"
    /// because the page's dialog host never registered <see cref="ReconstructView"/>.</summary>
    [AvaloniaFact]
    public void Page_dialog_host_registers_the_Reconstruct_dialog()
    {
        using var page = As(() => new SimulationViewModel());
        var settings = new ReconstructionSettings
        {
            Method = ReconstructionMethod.Fbp, Kernel = "Standard", Matrix = 512, FieldOfViewMm = 250, SliceThicknessMm = 5, SliceIncrementMm = 5,
        };
        var error = Record.Exception(() => page.Dialog.CreateDialog(new ReconstructViewModel(settings, settings)));
        Assert.Null(error);
    }
}
