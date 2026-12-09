using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>The viewer's ribbon: the custom preset row. (The status line beside the tab headers became the banner over the panes, DCM-02.)</summary>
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
}
