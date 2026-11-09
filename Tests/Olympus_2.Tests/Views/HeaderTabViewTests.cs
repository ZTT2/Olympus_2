using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;

namespace Olympus_2.Tests.Views;

public class HeaderTabViewTests
{
    private static ViewerHeaderTab TabOf(DicomViewerView view) =>
        view.GetVisualDescendants().OfType<ViewerHeaderTab>().Single();

    private static async Task WithLoadedViewer(Func<DicomViewerViewModel, ViewerHeaderTab, Task> body)
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 4);
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ActivePane.LoadTask;
        vm.SelectedSideTab = SidePanelTab.Header;
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1400, Height = 900, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            await body(vm, TabOf(view));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_header_tab_opens_on_the_summary()
    {
        await WithLoadedViewer((vm, tab) =>
        {
            Assert.True(tab.FindControl<Control>("SummaryView")!.IsVisible);
            Assert.False(tab.FindControl<Control>("TagList")!.IsVisible);
            return Task.CompletedTask;
        });
    }

    [AvaloniaFact]
    public async Task Show_all_tags_shows_the_tag_list_and_back_returns()
    {
        await WithLoadedViewer(async (vm, tab) =>
        {
            // A button runs its command from its own click handling, not from a raised Click event: run the command.
            var showAll = tab.FindControl<Button>("ShowAllTagsButton")!;
            Assert.True(showAll.IsVisible);
            showAll.Command!.Execute(showAll.CommandParameter);
            Dispatcher.UIThread.RunJobs();
            await vm.HeaderTask;
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.ShowAllTags);
            Assert.True(tab.FindControl<Control>("TagList")!.IsVisible);
            Assert.False(tab.FindControl<Control>("SummaryView")!.IsVisible);

            var back = tab.FindControl<Button>("BackToSummaryButton")!;
            Assert.True(back.IsVisible);
            back.Command!.Execute(back.CommandParameter);
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.ShowAllTags);
            Assert.True(tab.FindControl<Control>("SummaryView")!.IsVisible);
            Assert.False(tab.FindControl<Control>("TagList")!.IsVisible);
        });
    }

    [AvaloniaFact]
    public async Task Typing_in_the_filter_shows_the_tag_list()
    {
        await WithLoadedViewer(async (vm, tab) =>
        {
            vm.HeaderFilter = "Patient";
            Dispatcher.UIThread.RunJobs();
            await vm.HeaderTask;
            Dispatcher.UIThread.RunJobs();
            Assert.True(tab.FindControl<Control>("TagList")!.IsVisible);
            Assert.False(tab.FindControl<Control>("SummaryView")!.IsVisible);
        });
    }

    [AvaloniaFact]
    public async Task Copy_summary_reports_in_the_status_line_without_a_clipboard()
    {
        await WithLoadedViewer((vm, tab) =>
        {
            tab.FindControl<Button>("CopySummaryButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            // Without a clipboard (as in headless tests) the summary was not copied, and the status line says so.
            var hasClipboard = TopLevel.GetTopLevel(tab)?.Clipboard is not null;
            Assert.Equal(hasClipboard ? "Summary copied." : "Could not copy the summary.", vm.StatusText);
            return Task.CompletedTask;
        });
    }

    [AvaloniaFact]
    public void Indentation_stops_at_four_levels()
    {
        Assert.Equal(new Thickness(48, 0, 0, 0),
            ViewerHeaderTab.DepthIndent.Convert(4, typeof(Thickness), null, CultureInfo.InvariantCulture));
        Assert.Equal(new Thickness(48, 0, 0, 0),
            ViewerHeaderTab.DepthIndent.Convert(7, typeof(Thickness), null, CultureInfo.InvariantCulture));
    }

    [AvaloniaFact]
    public void An_empty_pane_shows_the_empty_state()
    {
        using var vm = new DicomViewerViewModel();
        vm.SelectedSideTab = SidePanelTab.Header;
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1400, Height = 900, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var tab = TabOf(view);
            var text = tab.GetVisualDescendants().OfType<TextBlock>().First(b => b.Text == "No header to show");
            Assert.True(text.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }
}
