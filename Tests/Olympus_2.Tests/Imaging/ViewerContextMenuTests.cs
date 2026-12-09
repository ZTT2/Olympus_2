using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using PixelPoint = Olympus_2.Models.Imaging.PixelPoint;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// The pane's mouse buttons (middle-drag window/level, right-drag pan, right click context menu) and what the
/// viewer context menu offers.
/// </summary>
public class ViewerContextMenuTests
{
    public ViewerContextMenuTests() => TestEnvironment.UseInvariantNumbers();

    /// <summary>A viewer with one CT series open in its first pane.</summary>
    private static async Task<DicomViewerViewModel> Viewer(TempFolder t)
    {
        SyntheticDicom.WriteCtSeries(t.Path, 3, seriesDescription: "A");
        var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        vm.OpenInPane(vm.Series.Single(), vm.Panes[0]);
        await vm.Panes[0].LoadTask;
        vm.ActivePane = vm.Panes[0];
        return vm;
    }

    /// <summary>The canvas of pane 1 inside a host that carries the viewer, as the viewer page does.</summary>
    private static (Window Window, DicomImageCanvas Canvas) Show(DicomViewerViewModel vm)
    {
        var canvas = new DicomImageCanvas { Pane = vm.Panes[0], Tool = vm.Tool, Width = 320, Height = 320 };
        var host = new UserControl { DataContext = vm, Content = canvas };
        var window = TestWindows.Show(host, 320, 320);
        return (window, canvas);
    }

    private static Annotation Draw(ViewerPaneViewModel pane, ViewerTool tool, PixelPoint from, PixelPoint to)
    {
        var a = pane.BeginShape(tool, from)!;
        pane.UpdateShape(to);
        pane.EndShape(to);
        return a;
    }

    [AvaloniaFact]
    public async Task Middle_drag_changes_the_window_and_level_and_does_not_pan()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, canvas) = Show(vm);
        try
        {
            var pane = vm.Panes[0];
            var before = pane.Window;
            window.MouseDown(new Point(100, 100), MouseButton.Middle);
            window.MouseMove(new Point(140, 130), RawInputModifiers.MiddleMouseButton);
            window.MouseUp(new Point(140, 130), MouseButton.Middle);
            Dispatcher.UIThread.RunJobs();

            Assert.NotEqual(before, pane.Window);
            Assert.Equal(0, pane.PanX);
            Assert.Equal(0, pane.PanY);
            Assert.Null(canvas.OpenMenuEntries);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Right_drag_pans_and_opens_no_menu()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, canvas) = Show(vm);
        try
        {
            var pane = vm.Panes[0];
            var before = pane.Window;
            window.MouseDown(new Point(100, 100), MouseButton.Right);
            window.MouseMove(new Point(130, 100), RawInputModifiers.RightMouseButton);
            window.MouseMove(new Point(160, 120), RawInputModifiers.RightMouseButton);
            window.MouseUp(new Point(160, 120), MouseButton.Right);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(60, pane.PanX, 3);
            Assert.Equal(20, pane.PanY, 3);
            Assert.Equal(before, pane.Window);
            Assert.Null(canvas.OpenMenuEntries);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_right_click_within_the_drag_threshold_opens_the_menu_and_does_not_pan()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, canvas) = Show(vm);
        try
        {
            var pane = vm.Panes[0];
            window.MouseDown(new Point(100, 100), MouseButton.Right);
            window.MouseMove(new Point(102, 101), RawInputModifiers.RightMouseButton);   // a shaky click, under 4 px
            window.MouseUp(new Point(102, 101), MouseButton.Right);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(0, pane.PanX);
            Assert.Equal(0, pane.PanY);
            var entries = Assert.IsAssignableFrom<IReadOnlyList<ViewerMenuEntry>>(canvas.OpenMenuEntries);
            Assert.Equal(new[] { ViewerContextMenu.ToolsLabel, ViewerContextMenu.ColourLabel, ViewerContextMenu.ResetLabel, ViewerContextMenu.ExportLabel },
                entries.Select(e => e.Label));
            Assert.Equal(vm.ToolOptions.Select(o => o.Label), entries[0].Children!.Select(e => e.Label));
            Assert.Equal(vm.LutOptions.Select(l => l.Name), entries[1].Children!.Select(e => e.Label));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_right_click_on_a_measurement_selects_it_and_offers_delete()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var pane = vm.Panes[0];
        var kept = Draw(pane, ViewerTool.Distance, new PixelPoint(5, 5), new PixelPoint(25, 5));
        var target = Draw(pane, ViewerTool.Distance, new PixelPoint(10, 40), new PixelPoint(40, 40));
        pane.Selected = kept;
        var (window, canvas) = Show(vm);
        try
        {
            var at = canvas.TranslatePoint(canvas.ImageToScreen(new PixelPoint(25, 40)), window)!.Value;
            window.MouseDown(at, MouseButton.Right);
            window.MouseUp(at, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(target, pane.Selected);
            var entries = canvas.OpenMenuEntries!;
            Assert.Equal(ViewerContextMenu.DeleteLabel, entries[^1].Label);

            entries[^1].Run();
            Assert.Equal(new[] { kept }, pane.Annotations);
            Assert.Null(pane.Selected);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_black_out_editor_host_has_no_menu_but_still_pans()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var pane = vm.Panes[0];
        var canvas = new DicomImageCanvas { Pane = pane, Width = 320, Height = 320 };   // no viewer above it
        var window = TestWindows.Show(canvas, 320, 320);
        try
        {
            window.MouseDown(new Point(100, 100), MouseButton.Right);
            window.MouseUp(new Point(100, 100), MouseButton.Right);
            Assert.Null(canvas.OpenMenuEntries);

            window.MouseDown(new Point(100, 100), MouseButton.Right);
            window.MouseMove(new Point(150, 100), RawInputModifiers.RightMouseButton);
            window.MouseUp(new Point(150, 100), MouseButton.Right);
            Assert.Equal(50, pane.PanX, 3);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_menu_lists_the_ribbon_tools_in_their_groups_and_ticks_the_current_one()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var pane = vm.Panes[0];
        vm.Tool = ViewerTool.Ellipse;

        var entries = ViewerContextMenu.Build(vm, pane, under: null);

        // Common actions first: the tools submenu, built from the ribbon's tool list (same order, icons, groups, shortcuts).
        var tools = entries[0].Children!;
        Assert.Equal(ViewerContextMenu.ToolsLabel, entries[0].Label);
        Assert.Equal(vm.ToolOptions.Select((o, i) => (o.Label, o.Icon, i > 0 && o.StartsGroup, o.Shortcut)),
            tools.Select(e => (e.Label, e.Icon, e.StartsGroup, e.Shortcut)));
        Assert.Equal("Ellipse", Assert.Single(tools, e => e.IsChecked).Label);
        Assert.Equal(ViewerShortcuts.ChooseSelectTool, tools.Single(e => e.Label == "Select").Shortcut);
        var reset = entries[^2];
        Assert.Equal(ViewerContextMenu.ResetLabel, reset.Label);
        Assert.True(reset.StartsGroup);
        Assert.Equal(ViewerShortcuts.ResetView, reset.Shortcut);
        // Export PNG with its key (DCM-10); Key image and Set as baseline only on a saved series.
        Assert.Equal(ViewerContextMenu.ExportLabel, entries[^1].Label);
        Assert.Equal(ViewerShortcuts.ExportPng, entries[^1].Shortcut);
        Assert.DoesNotContain(entries, e => e.Label is ViewerContextMenu.KeyImageLabel or ViewerContextMenu.BaselineLabel);
        Assert.DoesNotContain(entries, e => e.Label == ViewerContextMenu.DeleteLabel);

        // With a measurement under the pointer Send to reading and Delete are added; Delete comes last, after a separator, with its shortcut.
        var a = Draw(pane, ViewerTool.Distance, new PixelPoint(5, 5), new PixelPoint(25, 5));
        var withDelete = ViewerContextMenu.Build(vm, pane, a);
        var delete = withDelete[^1];
        Assert.Equal(ViewerContextMenu.DeleteLabel, delete.Label);
        Assert.True(delete.StartsGroup);
        Assert.True(delete.IsDestructive);
        Assert.Equal(ViewerShortcuts.DeleteMeasurement, delete.Shortcut);
        Assert.Equal(ViewerContextMenu.SendLabel, withDelete[^2].Label);
        Assert.Equal(entries.Count + 2, withDelete.Count);
    }

    [AvaloniaFact]
    public async Task The_menu_keeps_to_the_menu_standard()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var pane = vm.Panes[0];
        var a = Draw(pane, ViewerTool.Distance, new PixelPoint(5, 5), new PixelPoint(25, 5));

        var entries = ViewerContextMenu.Build(vm, pane, a);

        Assert.True(entries.Count <= 8, $"{entries.Count} top-level items");
        foreach (var label in entries.Select(e => e.Label))
            // Sentence case; an abbreviation in capitals (PNG) is a word of its own.
            Assert.True(char.IsUpper(label[0]) && label.Split(' ').Skip(1).All(w => w.All(c => !char.IsUpper(c)) || w.Length > 1 && w.All(char.IsUpper)),
                $"\"{label}\" is not sentence case");
        Assert.Equal(ViewerContextMenu.DeleteLabel, entries[^1].Label);
        Assert.Single(entries, e => e.IsDestructive);
    }

    [AvaloniaFact]
    public async Task The_opened_menu_shows_submenus_shortcut_hints_and_delete_last()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var pane = vm.Panes[0];
        Draw(pane, ViewerTool.Distance, new PixelPoint(10, 40), new PixelPoint(40, 40));
        var (window, canvas) = Show(vm);
        try
        {
            var at = canvas.TranslatePoint(canvas.ImageToScreen(new PixelPoint(25, 40)), window)!.Value;
            window.MouseDown(at, MouseButton.Right);
            window.MouseUp(at, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();

            var items = canvas.OpenMenu!.Items.OfType<MenuItem>().ToList();
            Assert.Equal(new[] { ViewerContextMenu.ToolsLabel, ViewerContextMenu.ColourLabel, ViewerContextMenu.ResetLabel, ViewerContextMenu.ExportLabel, ViewerContextMenu.SendLabel, ViewerContextMenu.DeleteLabel },
                items.Select(i => i.Header as string));
            Assert.All(items, i => Assert.NotNull(i.Icon));
            var delete = items[^1];
            Assert.Equal(ViewerShortcuts.DeleteMeasurement, delete.InputGesture);
            Assert.Contains("Destructive", delete.Classes);
            Assert.IsType<Separator>(canvas.OpenMenu.Items[canvas.OpenMenu.Items.Count - 2]);
            var tools = items[0].Items.OfType<MenuItem>().ToList();
            Assert.Equal(vm.ToolOptions.Select(o => o.Label), tools.Select(i => i.Header as string));
            Assert.Equal(ViewerShortcuts.ChooseSelectTool, tools[0].InputGesture);
            canvas.OpenMenu.Close();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Menu_entries_choose_the_tool_and_reset_the_view()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var pane = vm.Panes[0];
        var entries = ViewerContextMenu.Build(vm, pane, under: null);

        entries[0].Children!.Single(e => e.Label == "Distance").Run();
        Assert.Equal(ViewerTool.Distance, vm.Tool);
        Assert.Equal(ViewerTool.Distance, vm.SelectedToolOption?.Tool);   // the ribbon follows

        pane.Pan(30, 10, notify: false);
        pane.SetZoom(2, notify: false);
        entries.Single(e => e.Label == ViewerContextMenu.ResetLabel).Run();
        Assert.Equal(0, pane.PanX);
        Assert.Equal(1, pane.Zoom);
    }
}
