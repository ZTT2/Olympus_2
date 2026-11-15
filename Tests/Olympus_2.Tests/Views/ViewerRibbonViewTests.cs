using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>The viewer's ribbon: the custom preset row and the status line beside the tab headers.</summary>
public class ViewerRibbonViewTests
{
    [Fact]
    public void A_custom_preset_row_has_a_column_each_for_the_check_the_name_and_the_value()
    {
        // The XAML is compiled into the assembly, so read the source file of the ribbon (ViewerRibbonTabs, shared by the viewer).
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Views", "ViewerRibbonTabs.axaml"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var xaml = XDocument.Load(Path.Combine(dir!.FullName, "Views", "ViewerRibbonTabs.axaml"));
        // The row template of the ItemsControl bound to CustomPresets: its button's grid holds a check, a name and a value.
        var items = xaml.Descendants().Single(e => e.Name.LocalName == "ItemsControl"
            && (string?)e.Attribute("ItemsSource") == "{Binding CustomPresets}");
        var button = items.Descendants().First(e => e.Name.LocalName == "Button"
            && ((string?)e.Attribute("Classes"))?.Contains("PresetRow") == true);
        var grid = button.Elements().Single(e => e.Name.LocalName == "Grid");
        Assert.Equal("Auto,*,Auto", (string?)grid.Attribute("ColumnDefinitions"));
        var columns = grid.Elements().Select(e => (string?)e.Attribute("Grid.Column") ?? "0").ToList();
        Assert.Equal(new[] { "0", "1", "2" }, columns);
    }

    [AvaloniaFact]
    public void A_long_status_text_never_covers_the_ribbon_tab_headers()
    {
        using var vm = new DicomViewerViewModel();
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 720, Height = 800, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            vm.StatusText = new string('x', 200);
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();

            var status = view.FindControl<TextBlock>("StatusLine")!;
            var ribbon = view.FindControl<TabControl>("Ribbon")!;
            var tabs = ribbon.GetVisualDescendants().OfType<TabItem>().Where(t => t.IsVisible).ToList();
            Assert.NotEmpty(tabs);
            Assert.True(status.IsVisible);
            Assert.True(status.Bounds.Width > 0);
            var statusBounds = new Rect(status.TranslatePoint(new Point(0, 0), view)!.Value, status.Bounds.Size);
            foreach (var tab in tabs)
            {
                var bounds = new Rect(tab.TranslatePoint(new Point(0, 0), view)!.Value, tab.Bounds.Size);
                Assert.False(statusBounds.Intersects(bounds), $"the status line {statusBounds} covers the tab {tab.Header} {bounds}");
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_status_line_is_hidden_when_less_than_60_px_remain()
    {
        using var vm = new DicomViewerViewModel();
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 320, Height = 800, Content = view };
        try
        {
            window.Show();
            vm.StatusText = "Imported 3 series.";
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();
            Assert.False(view.FindControl<TextBlock>("StatusLine")!.IsVisible);
        }
        finally { window.Close(); }
    }
}
