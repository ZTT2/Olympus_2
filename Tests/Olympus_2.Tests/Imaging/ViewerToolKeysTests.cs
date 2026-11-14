using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Imaging;

/// <summary>The single-key shortcuts of the viewer's tools: one map, the key handler, the context menu and the ribbon tooltips.</summary>
public class ViewerToolKeysTests
{
    /// <summary>The decided keys. Select keeps Escape; Text has none, because T shows or hides the image text.</summary>
    private static readonly (ViewerTool Tool, Key Key, string Text)[] Decided =
    {
        (ViewerTool.Pointer, Key.Escape, "Esc"), (ViewerTool.Pan, Key.P, "P"), (ViewerTool.Zoom, Key.Z, "Z"),
        (ViewerTool.Distance, Key.D, "D"), (ViewerTool.Angle, Key.A, "A"), (ViewerTool.Ellipse, Key.E, "E"),
        (ViewerTool.Rectangle, Key.R, "R"), (ViewerTool.Freehand, Key.F, "F"), (ViewerTool.Profile, Key.L, "L"),
        (ViewerTool.Probe, Key.X, "X"),
    };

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

    private static (Window Window, DicomViewerView View) ShowPage(DicomViewerViewModel vm)
    {
        var view = new DicomViewerView { DataContext = vm };
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static void Press(Avalonia.Interactivity.Interactive target, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = target });

    [AvaloniaFact]
    public void The_map_has_every_tool_once_except_text_with_the_decided_keys()
    {
        Assert.Equal(Decided.Length, ViewerShortcuts.ToolKeys.Count);
        foreach (var (tool, key, text) in Decided)
        {
            var gesture = Assert.IsType<KeyGesture>(ViewerShortcuts.ForTool(tool));
            Assert.Equal(key, gesture.Key);
            Assert.Equal(KeyModifiers.None, gesture.KeyModifiers);
            Assert.Equal(text, ViewerShortcuts.Text(gesture));
            Assert.Equal(tool, ViewerShortcuts.ToolFor(key, KeyModifiers.None));
        }
        Assert.Null(ViewerShortcuts.ForTool(ViewerTool.Text));
        Assert.Equal(Enum.GetValues<ViewerTool>().Length - 1, ViewerShortcuts.ToolKeys.Count);
        Assert.Equal(ViewerShortcuts.ToolKeys.Count, ViewerShortcuts.ToolKeys.Values.Select(g => g.Key).Distinct().Count());
    }

    [AvaloniaFact]
    public void No_tool_key_is_a_key_the_viewer_already_uses()
    {
        var taken = new[] { ViewerShortcuts.ToggleImageText.Key, ViewerShortcuts.ToggleCine.Key, ViewerShortcuts.DeleteMeasurement.Key,
            Key.Back, Key.Up, Key.Down, Key.PageUp, Key.PageDown, Key.D1, Key.D2, Key.D3, Key.D4, Key.D5, Key.D6 };
        foreach (var (tool, gesture) in ViewerShortcuts.ToolKeys)
            if (tool != ViewerTool.Pointer) Assert.DoesNotContain(gesture.Key, taken);
    }

    [AvaloniaFact]
    public void A_key_with_a_modifier_chooses_no_tool_and_an_unknown_key_chooses_none()
    {
        Assert.Null(ViewerShortcuts.ToolFor(Key.Z, KeyModifiers.Control));
        Assert.Null(ViewerShortcuts.ToolFor(Key.P, KeyModifiers.Alt));
        Assert.Null(ViewerShortcuts.ToolFor(Key.D, KeyModifiers.Meta));
        Assert.Null(ViewerShortcuts.ToolFor(Key.E, KeyModifiers.Shift));
        Assert.Null(ViewerShortcuts.ToolFor(Key.T, KeyModifiers.None));
        Assert.Null(ViewerShortcuts.ToolFor(Key.Q, KeyModifiers.None));
    }

    [AvaloniaFact]
    public void The_tool_list_reads_its_shortcuts_from_the_map_and_shows_them_in_the_tooltips()
    {
        using var vm = new DicomViewerViewModel();
        foreach (var option in vm.ToolOptions)
        {
            Assert.Equal(ViewerShortcuts.ForTool(option.Tool), option.Shortcut);
            if (ViewerShortcuts.ForTool(option.Tool) is { } g) Assert.EndsWith($"({ViewerShortcuts.Text(g)})", option.ToolTipText);
            else Assert.Equal(option.Tip, option.ToolTipText);   // Text has no key: its tooltip is unchanged
        }
        Assert.Equal("Pixel value at a point (X)", vm.ToolOptions.Single(o => o.Tool == ViewerTool.Probe).ToolTipText);
        Assert.Equal("Elliptical ROI: mean, SD, area (E)", vm.ToolOptions.Single(o => o.Tool == ViewerTool.Ellipse).ToolTipText);
    }

    [AvaloniaFact]
    public async Task A_key_press_chooses_the_tool_as_clicking_it_in_the_ribbon_does()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = ShowPage(vm);
        try
        {
            foreach (var (tool, key, _) in Decided.Where(d => d.Tool != ViewerTool.Pointer))
            {
                vm.Tool = ViewerTool.Pointer;
                Press(view, key);
                Assert.Equal(tool, vm.Tool);
                Assert.Equal(tool, vm.SelectedToolOption?.Tool);   // the ribbon follows
            }
            Press(view, Key.Escape);
            Assert.Equal(ViewerTool.Pointer, vm.Tool);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_key_press_with_control_alt_or_meta_held_does_not_choose_a_tool()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = ShowPage(vm);
        try
        {
            foreach (var modifiers in new[] { KeyModifiers.Control, KeyModifiers.Alt, KeyModifiers.Meta })
            {
                Press(view, Key.Z, modifiers);
                Press(view, Key.D, modifiers);
                Assert.Equal(ViewerTool.Pointer, vm.Tool);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_key_typed_in_a_text_box_or_number_box_does_not_choose_a_tool()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = ShowPage(vm);
        try
        {
            vm.SelectedSideTab = SidePanelTab.Header;
            Dispatcher.UIThread.RunJobs();
            var box = view.GetVisualDescendants().OfType<TextBox>().First();
            Press(box, Key.E);
            Press(box, Key.D);
            Assert.Equal(ViewerTool.Pointer, vm.Tool);

            // The Window / Level boxes are number boxes: the same guard.
            var number = view.GetVisualDescendants().OfType<NumericUpDown>().First();
            Press(number, Key.R);
            Press(number, Key.L);
            Assert.Equal(ViewerTool.Pointer, vm.Tool);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_t_key_still_shows_or_hides_the_image_text_and_chooses_no_tool()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = ShowPage(vm);
        try
        {
            Assert.True(vm.ShowImageText);
            Press(view, Key.T);
            Assert.False(vm.ShowImageText);
            Assert.Equal(ViewerTool.Pointer, vm.Tool);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_ribbon_tool_buttons_show_the_key_in_their_tooltip()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var (window, view) = ShowPage(vm);
        try
        {
            var toolList = view.FindControl<ListBox>("ToolList")!;
            var tips = toolList.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("RibbonTool"))
                .Select(b => ToolTip.GetTip(b) as string).ToList();
            Assert.Equal(vm.ToolOptions.Select(o => o.ToolTipText), tips);
            foreach (var (tool, _, text) in Decided)
                Assert.EndsWith($"({text})", tips[vm.ToolOptions.ToList().FindIndex(o => o.Tool == tool)]);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_context_menu_shows_each_tools_key_beside_it()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var canvas = new DicomImageCanvas { Pane = vm.Panes[0], Tool = vm.Tool, Width = 320, Height = 320 };
        var host = new UserControl { DataContext = vm, Content = canvas };
        var window = new Window { Width = 320, Height = 320, Content = host };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            window.MouseDown(new Point(100, 100), MouseButton.Right);
            window.MouseUp(new Point(100, 100), MouseButton.Right);
            Dispatcher.UIThread.RunJobs();

            // Read the items while the menu is open: a submenu's items bind only then.
            var tools = canvas.OpenMenu!.Items.OfType<MenuItem>().First().Items.OfType<MenuItem>().ToList();
            Assert.Equal(vm.ToolOptions.Select(o => o.Label), tools.Select(i => i.Header as string));
            foreach (var (tool, _, text) in Decided)
            {
                var item = tools[vm.ToolOptions.ToList().FindIndex(o => o.Tool == tool)];
                Assert.Equal(text, ViewerShortcuts.Text(Assert.IsType<KeyGesture>(item.InputGesture)));
            }
            Assert.Null(tools.Single(i => i.Header as string == "Text").InputGesture);
            canvas.OpenMenu.Close();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task The_menu_entries_carry_the_same_shortcuts_as_the_tool_list()
    {
        using var t = new TempFolder();
        using var vm = await Viewer(t);
        var tools = ViewerContextMenu.Build(vm, vm.Panes[0], under: null)[0].Children!;
        Assert.Equal(vm.ToolOptions.Select(o => (o.Label, o.Shortcut)), tools.Select(e => (e.Label, e.Shortcut)));
        Assert.Equal(Decided.Length, tools.Count(e => e.Shortcut is not null));
    }
}
