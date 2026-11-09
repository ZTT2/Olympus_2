using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The DICOM Viewer's ribbon: nothing of the former toolbar was lost, and the page shows the tabs the layout lists.</summary>
public class ViewerRibbonTests
{
    [Fact]
    public void Ribbon_hosts_every_former_toolbar_command_exactly_once()
    {
        var names = ViewerRibbonLayout.AllCommandNames();
        Assert.Equal(names.Count, names.Distinct().Count());
        foreach (var expected in new[] { "ApplyPresetCommand", "ToggleInvertCommand", "ResetViewCommand", "ToggleCineCommand",
                     "SetLayoutCommand", "SaveToUnitCommand", "CompareWithBaselineCommand", "MarkAsKeyImageCommand",
                     "MarkAsBaselineCommand", "ExportPngCommand", "ImportFilesCommand", "ImportFolderCommand", "ToggleImageTextCommand" })
            Assert.Contains(expected, names);
    }

    [Fact]
    public void Every_ribbon_command_name_is_a_real_command_on_the_view_model()
    {
        foreach (var name in ViewerRibbonLayout.AllCommandNames())
            Assert.NotNull(typeof(DicomViewerViewModel).GetProperty(name));
    }

    [Fact]
    public void Hosted_viewer_has_no_series_tab()
        => Assert.DoesNotContain(ViewerRibbonLayout.TabsFor(isHosted: true), t => t.Name == "Series");

    [Fact]
    public void Hosted_viewer_has_no_save_to_unit()
        => Assert.DoesNotContain(nameof(DicomViewerViewModel.SaveToUnitCommand),
            ViewerRibbonLayout.TabsFor(isHosted: true).SelectMany(t => t.Groups).SelectMany(g => g.CommandNames));

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_page_shows_the_ribbon_tabs_of_the_layout(bool hosted)
    {
        using var vm = hosted ? new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true)) : new DicomViewerViewModel();
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        try
        {
            var ribbon = view.FindControl<TabControl>("Ribbon")!;
            var shown = ribbon.Items.OfType<TabItem>().Where(t => t.IsVisible).Select(t => t.Header as string).ToList();
            Assert.Equal(ViewerRibbonLayout.TabsFor(hosted).Select(t => t.Name), shown);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Selecting_a_tab_while_the_ribbon_is_minimised_shows_it_again()
    {
        using var vm = new DicomViewerViewModel();
        vm.ToggleRibbonCommand.Execute(null);
        Assert.True(vm.IsRibbonMinimised);
        vm.SelectedRibbonTab = 2;
        Assert.False(vm.IsRibbonMinimised);
        vm.ToggleRibbonCommand.Execute(null);
        vm.ToggleRibbonCommand.Execute(null);
        Assert.False(vm.IsRibbonMinimised);
    }

    [AvaloniaFact]
    public void Switching_ribbon_tabs_keeps_the_ribbon_height()
    {
        using var vm = new DicomViewerViewModel();
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        try
        {
            var ribbon = view.FindControl<TabControl>("Ribbon")!;
            var heights = new List<double>();
            for (var i = 0; i < ribbon.ItemCount; i++)
            {
                vm.SelectedRibbonTab = i;
                view.Measure(new Avalonia.Size(1200, 800));
                view.Arrange(new Avalonia.Rect(0, 0, 1200, 800));
                heights.Add(ribbon.Bounds.Height);
            }
            Assert.All(heights, h => Assert.Equal(heights[0], h, 3));
            Assert.Contains(ribbon.GetVisualDescendants().OfType<ScrollViewer>(), s => s.Classes.Contains("RibbonRow") && s.Height == 72);
        }
        finally
        {
            window.Close();
        }
    }
}
