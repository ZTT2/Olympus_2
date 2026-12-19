using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The DICOM Viewer's ribbon: nothing of the former toolbar was lost, and the page shows the tabs the layout lists.</summary>
public class ViewerRibbonTests
{
    [Fact]
    public void Ribbon_and_series_tab_host_every_former_toolbar_command_exactly_once()
    {
        var names = ViewerRibbonLayout.AllCommandNames().Concat(ViewerRibbonLayout.SeriesTabCommandNames).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        foreach (var expected in new[] { "ApplyPresetCommand", "ToggleInvertCommand", "ResetViewCommand", "ToggleCineCommand",
                     "SetLayoutCommand", "SaveToUnitCommand", "CompareWithBaselineCommand", "MarkAsKeyImageCommand",
                     "MarkAsBaselineCommand", "ExportPngCommand", "ImportFilesCommand", "ImportFolderCommand", "ToggleImageTextCommand" })
            Assert.Contains(expected, names);
    }

    [Fact]
    public void Every_ribbon_command_name_is_a_real_command_on_the_view_model()
    {
        foreach (var name in ViewerRibbonLayout.AllCommandNames().Concat(ViewerRibbonLayout.SeriesTabCommandNames))
            Assert.NotNull(typeof(DicomViewerViewModel).GetProperty(name));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Home_has_tools_then_window_presets_and_colour_and_no_import(bool hosted)
    {
        var tabs = ViewerRibbonLayout.TabsFor(hosted);
        var home = tabs.Single(t => t.Name == ViewerRibbonLayout.HomeTab);
        Assert.Equal(new[] { "Tools", "Window", "View" }, home.Groups.Take(3).Select(g => g.Title));
        var window = home.Groups[1];
        Assert.Contains(nameof(DicomViewerViewModel.ApplyPresetCommand), window.CommandNames);
        Assert.Contains(nameof(DicomViewerViewModel.SelectedLut), window.CommandNames);
        Assert.Contains(nameof(DicomViewerViewModel.NudgeWindowCommand), window.CommandNames);
        Assert.DoesNotContain(tabs.Single(t => t.Name == ViewerRibbonLayout.ImageTab).Groups, g => g.Title == "Window");
        var names = tabs.SelectMany(t => t.Groups).SelectMany(g => g.CommandNames).ToList();
        Assert.DoesNotContain(nameof(DicomViewerViewModel.ImportFilesCommand), names);
        Assert.DoesNotContain(nameof(DicomViewerViewModel.ImportFolderCommand), names);
    }

    [AvaloniaFact]
    public void Import_is_the_page_headers_one_primary_and_save_series_its_secondary_not_on_the_ribbon()
    {
        using var vm = new DicomViewerViewModel();
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1600, Height = 900, Content = view };
        window.Show();
        try
        {
            var ribbon = view.FindControl<TabControl>("Ribbon")!;
            var ribbonButtons = ribbon.GetLogicalDescendants().OfType<Button>().ToList();
            Assert.DoesNotContain(ribbonButtons, b => ReferenceEquals(b.Command, vm.ImportFilesCommand) || ReferenceEquals(b.Command, vm.SaveToUnitCommand));

            var header = view.FindControl<Olympus_2.Controls.PageHeader>("PageHeader")!;
            Assert.True(header.IsEffectivelyVisible);
            Assert.Equal("DICOM Viewer", header.Title);
            Assert.Equal(DicomViewerViewModel.PageLead, header.Lead);
            Assert.Same(vm.ImportFilesCommand, header.PrimaryCommand);
            Assert.Equal("Import…", header.PrimaryText);
            Assert.Equal($"Import DICOM files, a DICOMDIR or a ZIP ({KeyMap.FormatKey("Ctrl+O")})", header.PrimaryToolTip);
            var primaries = view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("Primary")).ToList();
            Assert.Single(primaries);

            // The header's secondaries: Save series…, and Open in Site Workspace once a series is saved (DCM-04).
            var secondaries = Assert.IsType<StackPanel>(header.Secondary);
            var save = secondaries.Children.OfType<Button>().Single(b => b.Name == "SaveSeriesButton");
            Assert.False(secondaries.Children.OfType<Button>().Single(b => b.Name == "OpenInSiteWorkspaceButton").IsVisible);
            Assert.True(save.IsEffectivelyVisible);
            Assert.Same(vm.SaveToUnitCommand, save.Command);
            Assert.EndsWith($"({KeyMap.FormatKey("Ctrl+S")})", ToolTip.GetTip(save) as string);

            // The ⋯ menu: Import a folder, Export PNG (Ctrl+E), Pop out side panel.
            var headers = header.MenuItems.OfType<MenuItem>().Select(i => i.Header as string).ToList();
            Assert.Equal(new[] { "Import a folder…", "Export PNG", "Pop out side panel" }, headers);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(1, new[] { "1 × 1", "1 × 2", "2 × 2", "Link scrolling", "Link window/level", "Link zoom" })]
    [InlineData(2, new[] { "Invert", "Image text", "Export PNG" })]
    public void Layout_and_image_tabs_use_the_sample_labels(int tab, string[] labels)
    {
        using var vm = new DicomViewerViewModel { SelectedRibbonTab = tab };
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1600, Height = 900, Content = view };
        window.Show();
        try
        {
            var ribbon = view.FindControl<TabControl>("Ribbon")!;
            var row = ribbon.Items.OfType<TabItem>().ElementAt(tab).Content as Control;
            Assert.NotNull(row);
            var texts = row!.GetLogicalDescendants().Select(c => c switch
            {
                TextBlock t => t.Text,
                ContentControl { Content: string str } => str,
                _ => null,
            }).Where(t => t is not null).ToList();
            foreach (var label in labels) Assert.Contains(label, texts);
            foreach (var old in new[] { "Sync slices", "Mark as key image", "Mark as baseline", "Save to unit…", "Import files…" })
                Assert.DoesNotContain(old, texts);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void Hosted_viewer_has_no_series_group_and_no_save_to_unit()
    {
        var tabs = ViewerRibbonLayout.TabsFor(isHosted: true);
        Assert.DoesNotContain(tabs.SelectMany(t => t.Groups), g => g.Title == "Series");
        var names = tabs.SelectMany(t => t.Groups).SelectMany(g => g.CommandNames).ToList();
        Assert.DoesNotContain(nameof(DicomViewerViewModel.SaveToUnitCommand), names);
        Assert.DoesNotContain(nameof(DicomViewerViewModel.ImportFilesCommand), names);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_ribbon_has_three_tabs_and_the_page_an_analysis_tab_with_a_few_labelled_groups(bool hosted)
    {
        var tabs = ViewerRibbonLayout.TabsFor(hosted);
        var expected = new List<string> { ViewerRibbonLayout.HomeTab, ViewerRibbonLayout.LayoutTab, ViewerRibbonLayout.ImageTab };
        if (!hosted) expected.Add(ViewerRibbonLayout.AnalysisTab);
        Assert.Equal(expected, tabs.Select(t => t.Name));
        Assert.All(tabs, t => Assert.InRange(t.Groups.Count, 1, 4));
        Assert.All(tabs.SelectMany(t => t.Groups), g => Assert.False(string.IsNullOrWhiteSpace(g.Title)));
        var tools = Assert.Single(tabs.SelectMany(t => t.Groups), g => g.CommandNames.Contains(nameof(DicomViewerViewModel.SelectedToolOption)));
        Assert.Equal("Tools", tools.Title);
        Assert.Contains(tools, tabs[0].Groups);
    }

    [AvaloniaFact]
    public void Every_tool_appears_once_in_the_ribbon_and_once_in_the_context_menu_with_delete_last()
    {
        using var vm = new DicomViewerViewModel();
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1600, Height = 900, Content = view };
        window.Show();
        try
        {
            // Ribbon: the Tools group of the Home tab lists the tool list, each tool once, with its shortcut in the tooltip.
            var ribbon = view.FindControl<TabControl>("Ribbon")!;
            var home = ribbon.Items.OfType<TabItem>().First();
            Assert.Equal(ViewerRibbonLayout.HomeTab, home.Header);
            var toolList = view.FindControl<ListBox>("ToolList")!;
            Assert.Same(vm.ToolOptions, toolList.ItemsSource);
            Assert.Same(home, toolList.FindLogicalAncestorOfType<TabItem>());
            Assert.Equal("Tools", toolList.FindLogicalAncestorOfType<Olympus_2.Controls.RibbonGroup>()!.Header);
            Assert.Equal(vm.ToolOptions.Count, vm.ToolOptions.Select(o => o.Tool).Distinct().Count());
            var tips = toolList.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("RibbonTool"))
                .Select(b => ToolTip.GetTip(b) as string).ToList();
            Assert.Equal(vm.ToolOptions.Select(o => o.ToolTipText), tips);
            Assert.EndsWith("(Esc)", vm.ToolOptions.Single(o => o.Tool == ViewerTool.Pointer).ToolTipText);

            // Context menu: every tool once in "Choose tool"; Delete measurement last.
            var pane = vm.Panes[0];
            var annotation = new Olympus_2.Models.Imaging.Annotation(Olympus_2.Models.Imaging.AnnotationKind.Distance);
            var entries = ViewerContextMenu.Build(vm, pane, annotation);
            var menuTools = entries.Single(e => e.Label == ViewerContextMenu.ToolsLabel).Children!;
            Assert.Equal(vm.ToolOptions.Select(o => o.Label), menuTools.Select(e => e.Label));
            Assert.Equal(ViewerContextMenu.DeleteLabel, entries[^1].Label);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Window_and_level_boxes_are_named_by_their_labels()
    {
        Olympus_2.Services.AccessibleNames.Register();
        using var vm = new DicomViewerViewModel { SelectedRibbonTab = 0 };   // Home: the Window group
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1600, Height = 900, Content = view };
        window.Show();
        try
        {
            Olympus_2.Services.AccessibleNames.Refresh(view);
            var names = view.GetVisualDescendants().OfType<NumericUpDown>()
                .Select(b => Avalonia.Automation.AutomationProperties.GetName(b)).ToList();
            Assert.Equal(new[] { "Window", "Level" }, names);
        }
        finally
        {
            window.Close();
        }
    }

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
    public void The_analysis_tab_has_a_tile_per_phantom_analysis_and_opens_the_QA_tab()
    {
        using var vm = new DicomViewerViewModel();
        Assert.Equal(Olympus.PhantomQa.PhantomAnalyzers.All.Count, vm.PhantomTools.Count);
        Assert.All(vm.PhantomTools, t => Assert.False(string.IsNullOrWhiteSpace(t.Label)));
        Assert.Contains(vm.PhantomTools, t => t.Label == "ACR CT");
        Assert.Contains(vm.PhantomTools, t => t.Label == "ACR MRI");

        vm.RunPhantomAnalysisCommand.Execute(vm.PhantomTools[0]);   // no series yet: the QA tab opens and says what to open
        Assert.Equal(Olympus_2.Models.Imaging.SidePanelTab.PhantomAnalysis, vm.SelectedSideTab);
        Assert.True(vm.PhantomAnalysis.IsActive);

        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 2133, Height = 1200, Content = view };
        window.Show();
        try
        {
            vm.SelectedRibbonTab = 3;
            var ribbon = view.FindControl<TabControl>("Ribbon")!;
            var analysis = ribbon.Items.OfType<TabItem>().ElementAt(3);
            Assert.Equal(ViewerRibbonLayout.AnalysisTab, analysis.Header);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var texts = (analysis.Content as Control)!.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            foreach (var tool in vm.PhantomTools) Assert.Contains(tool.Label, texts);
            Assert.Contains("QA tab", texts);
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
            Assert.Contains(ribbon.GetVisualDescendants().OfType<ScrollViewer>(), s => s.Classes.Contains("RibbonRow") && s.Height == 84);
        }
        finally
        {
            window.Close();
        }
    }
}
