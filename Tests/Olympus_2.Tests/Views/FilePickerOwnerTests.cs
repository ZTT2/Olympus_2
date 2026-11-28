using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The Test Suites and Report Templates pages are the only writers of their lists' file pickers (finding A27-01): after the page
/// loads, the list's pick delegates belong to the page, not to a pane inside it, so Import and Export open the page's dialogs
/// (suite and template files include .zip).
/// </summary>
public sealed class FilePickerOwnerTests : AdminDatabaseTests
{
    private static Window Show(Control content)
    {
        var window = new Window { Width = 1600, Height = 900, Content = content };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void Test_Suites_list_pickers_are_the_pages_handlers_after_load()
    {
        using var page = new TestSuitesViewModel();
        var view = new TestSuitesView { DataContext = page };
        var window = Show(view);
        Assert.NotEmpty(view.GetVisualDescendants().OfType<SuiteListPane>());

        Assert.Same(view, page.List.PickOpenPath!.Target);
        Assert.Equal("PickOpenPathAsync", page.List.PickOpenPath.Method.Name);
        Assert.Same(view, page.List.PickSavePath!.Target);
        Assert.Equal("PickSavePathAsync", page.List.PickSavePath.Method.Name);
        Assert.Same(view, page.Releases.PickOpenPath!.Target);
        Assert.Equal("PickBundleOpenPathAsync", page.Releases.PickOpenPath.Method.Name);
        Assert.Same(view, page.Releases.PickSavePath!.Target);
        Assert.Equal("PickBundleSavePathAsync", page.Releases.PickSavePath.Method.Name);
        Assert.NotNull(page.List.ImportCommand);
        Assert.NotNull(page.List.ExportCommand);
        window.Close();
    }

    [AvaloniaFact]
    public void Report_Templates_list_pickers_are_the_pages_handlers_after_load()
    {
        using var page = new ReportTemplatesViewModel();
        var view = new ReportTemplatesView { DataContext = page };
        var window = Show(view);

        Assert.Same(view, page.List.PickOpenPath!.Target);
        Assert.Equal("PickOpenPathAsync", page.List.PickOpenPath.Method.Name);
        Assert.Same(view, page.List.PickSavePath!.Target);
        Assert.Equal("PickSavePathAsync", page.List.PickSavePath.Method.Name);
        window.Close();
    }
}
