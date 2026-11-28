using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Simulation.Pipeline;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 6.9c, key routing: on the page Ctrl+N New Study, F5 reload and Enter Open; on the study screen Ctrl+Enter Acquire, Ctrl+P
/// Preview Image and Ctrl+R Reconstruct… (disabled until it exists), none of them reaching the viewer's own keys and the viewer's
/// keys (P, R without a modifier) never reaching them.
/// </summary>
public class SimulationShortcutTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static Window Show(Control content)
    {
        var window = TestWindows.Show(content, 1920, 1080);
        return window;
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers, PhysicalKey physical, string? text)
    {
        window.KeyPress(key, modifiers, physical, text);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Ctrl_P_Ctrl_Enter_and_Ctrl_R_act_on_the_study_screen_and_never_reach_the_viewer_tools()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
        var previews = 0;
        var queued = 0;
        study.RequestPreview = (_, request) =>
        {
            previews++;
            return Task.FromResult<CtAcquisitionResult?>(JobFixtures.Result(request));
        };
        study.EnqueueAcquisition = (_, _, _) => ++queued;
        var view = new StudyScreenView { DataContext = study };
        var window = Show(view);
        try
        {
            // a Draft shows the preview in the viewer's place (review finding 3 of 6B): the keys go from the study screen's own controls
            Assert.False(view.ViewerView!.IsEffectivelyVisible);
            view.FindControl<Button>("BackButton")!.Focus();
            var tool = study.Viewer.Tool;

            Press(window, Key.P, RawInputModifiers.Control, PhysicalKey.P, "p");
            Assert.Equal(1, previews);
            Assert.Equal(tool, study.Viewer.Tool);

            Press(window, Key.R, RawInputModifiers.Control, PhysicalKey.R, "r");
            Assert.False(study.ReconstructCommand.CanExecute(null));
            Assert.Equal(tool, study.Viewer.Tool);

            Press(window, Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, null);
            Assert.Equal(1, queued);
        }
        finally { window.Close(); }

        // With the viewer on screen (an acquired study), its own P (a tool key, no modifier) stays the viewer's and Ctrl+P runs no preview.
        using var done = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Complete, "Done"));
        done.RequestPreview = (_, request) =>
        {
            previews++;
            return Task.FromResult<CtAcquisitionResult?>(JobFixtures.Result(request));
        };
        view = new StudyScreenView { DataContext = done };
        window = Show(view);
        try
        {
            var canvas = view.GetVisualDescendants().OfType<DicomImageCanvas>().First();
            canvas.Focus();
            var tool = done.Viewer.Tool;
            Press(window, Key.P, RawInputModifiers.Control, PhysicalKey.P, "p");
            Assert.Equal(1, previews);
            Assert.Equal(tool, done.Viewer.Tool);
            canvas.Focus();
            Press(window, Key.P, RawInputModifiers.None, PhysicalKey.P, "p");
            Assert.Equal(1, previews);
            Assert.NotEqual(tool, done.Viewer.Tool);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void On_the_page_F5_reloads_Enter_opens_the_selected_study_and_Ctrl_N_asks_for_a_new_one()
    {
        using var db = TestDatabase.Create();
        var first = SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "First");
        GlobalConfig.currentUser = Pat;
        try
        {
            using var page = new SimulationViewModel();
            var view = new SimulationView { DataContext = page };
            var window = Show(view);
            try
            {
                var tabs = view.FindControl<TabControl>("Tabs")!;
                var header = (TabItem)tabs.ContainerFromIndex(0)!;
                header.Focus();

                SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "Second");
                Assert.Single(page.Studies.Studies);
                Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
                Assert.Equal(2, page.Studies.Studies.Count);

                page.Studies.Select(first);
                header.Focus();
                Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Assert.Equal(first, page.OpenStudy?.StudyId);

                // Back to the tabs: Ctrl+N opens the New Study dialog (the page's DialogHost holds more than when it was empty).
                page.OpenStudy!.BackCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
                header.Focus();
                var host = view.GetVisualDescendants().OfType<DialogHost>().Single();
                var closedParts = host.GetVisualDescendants().Count();
                Press(window, Key.N, RawInputModifiers.Control, PhysicalKey.N, "n");
                Assert.True(host.GetVisualDescendants().Count() > closedParts, "Ctrl+N did not open the New Study dialog");
            }
            finally { window.Close(); }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    /// <summary>
    /// WP-50 A28-08: the page keys (Ctrl+N, F5) act on the page, not on a key pressed inside an open dialog: with New Study open and the
    /// focus in its name box, Ctrl+N must not ask for a second dialog and F5 must not reload the list underneath it.
    /// </summary>
    [AvaloniaFact]
    public void Page_keys_do_nothing_while_a_dialog_is_open()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Pat;
        try
        {
            using var page = new SimulationViewModel();
            var view = new SimulationView { DataContext = page };
            var window = Show(view);
            try
            {
                page.NewStudy();
                Dispatcher.UIThread.RunJobs();
                var box = view.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "StudyNameBox");
                var dialogs = view.GetVisualDescendants().OfType<NewStudyView>().Count();
                Assert.Equal(1, dialogs);

                SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "Behind the dialog");
                box.Focus();
                Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
                Assert.Empty(page.Studies.Studies);

                Press(window, Key.N, RawInputModifiers.Control, PhysicalKey.N, "n");
                Assert.Equal(dialogs, view.GetVisualDescendants().OfType<NewStudyView>().Count());
                Assert.Same(box, TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement());
            }
            finally { window.Close(); }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
