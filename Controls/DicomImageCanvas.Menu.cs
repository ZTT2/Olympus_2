using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Lucide.Avalonia;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

// The viewer context menu: a right click (not a drag) on a pane of the viewer page or a viewer window.
public partial class DicomImageCanvas
{
    private ContextMenu? _menu;

    /// <summary>The entries of the context menu opened last (null before the first one), for the tests.</summary>
    internal IReadOnlyList<ViewerMenuEntry>? OpenMenuEntries { get; private set; }

    /// <summary>The menu opened last (null before the first one), for the tests.</summary>
    internal ContextMenu? OpenMenu => _menu;

    /// <summary>
    /// Opens the menu for a click at <paramref name="at"/>. The measurement under the pointer is selected first,
    /// so the user sees what "Delete measurement" will remove. Hosts without a viewer (the black-out editor)
    /// have no menu.
    /// </summary>
    private void OpenContextMenu(Point at)
    {
        var pane = Pane;
        if (pane?.Frame is null || Viewer is not { } viewer) return;

        var under = pane.HitTest(ScreenToImage(at), 6 / Scale);
        if (under is not null) pane.Selected = under;

        var entries = ViewerContextMenu.Build(viewer, pane, under);
        OpenMenuEntries = entries;

        _menu?.Close();
        _menu = new ContextMenu { ItemsSource = MenuItems(this, entries) };
        _menu.Open(this);
    }

    /// <summary>
    /// The menu items of <paramref name="entries"/>, a separator before each group, submenus for entries with children; icons sized
    /// from <paramref name="host"/>'s resources. The Measurements tab's Send button uses it too.
    /// </summary>
    internal static List<object> MenuItems(Control host, IReadOnlyList<ViewerMenuEntry> entries)
    {
        var items = new List<object>();
        foreach (var entry in entries)
        {
            if (entry.StartsGroup && items.Count > 0) items.Add(new Separator());
            var icon = new LucideIcon { Kind = entry.Icon };
            if (host.FindResource("IconSizeSm") is double size) icon.Size = size;
            var item = new MenuItem
            {
                Header = entry.Label,
                Icon = icon,
                InputGesture = entry.Shortcut,
                ToggleType = entry.IsChecked ? MenuItemToggleType.Radio : MenuItemToggleType.None,
                IsChecked = entry.IsChecked,
                IsEnabled = entry.IsEnabled
            };
            if (entry.ToolTip is { } tip)
            {
                ToolTip.SetTip(item, tip);
                ToolTip.SetShowOnDisabled(item, true);
            }
            if (entry.IsDestructive) item.Classes.Add("Destructive");
            if (entry.Children is { } children)
            {
                item.ItemsSource = MenuItems(host, children);
            }
            else
            {
                var run = entry.Run;
                item.Click += (_, _) => run();
            }
            items.Add(item);
        }
        return items;
    }
}
