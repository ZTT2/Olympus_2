using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Focus mode in the Site Workspace's testing screen (item 25): the chip is offered there (before, a test hosted in a page had
/// no Focus mode at all), and turning it on moves the screen onto the shell's Focus mode layer, which covers the whole window.
/// </summary>
public class SiteWorkspaceFocusModeTests
{
    private static TestSessionEditorViewModel Hosted(SiteWorkspaceViewModel page)
    {
        Dispatcher.UIThread.RunJobs();
        return Assert.IsType<TestSessionEditorViewModel>(page.HostedEditor);
    }

    [AvaloniaFact]
    public void Focus_mode_moves_the_hosted_test_onto_the_shell_layer_and_back()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id);
            page.StartTestCommand.Execute(null);
            var editor = Hosted(page);
            Assert.True(editor.CanUseFocusMode);
            Assert.Same(editor, page.InlineHostedEditor);

            editor.ToggleFocusModeCommand.Execute(null);

            Assert.Same(editor, FocusLayer.Shared.Content);
            Assert.Null(page.InlineHostedEditor);
            Assert.NotNull(editor.FocusSteps);   // Table pages by default: one table at a time

            editor.IsFocusMode = false;   // Esc

            Assert.NotSame(editor, FocusLayer.Shared.Content);
            Assert.Same(editor, page.InlineHostedEditor);
        }
    }

    [AvaloniaFact]
    public void Closing_the_test_in_Focus_mode_clears_the_layer()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id);
            page.StartTestCommand.Execute(null);
            var editor = Hosted(page);
            editor.IsFocusMode = true;
            Assert.Same(editor, FocusLayer.Shared.Content);

            page.EndHosting();

            Assert.NotSame(editor, FocusLayer.Shared.Content);
            Assert.False(page.HostedOnFocusLayer);
        }
    }
}
