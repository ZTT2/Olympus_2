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

    /// <summary>
    /// Opens the menu for a click at <paramref name="at"/>. The measurement under the pointer is selected first,
    /// so the user sees what "Delete Measurement" will remove. Hosts without a viewer (the black-out editor)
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
        var items = new List<object>();
        foreach (var entry in entries)
        {
            if (entry.StartsGroup && items.Count > 0) items.Add(new Separator());
            var run = entry.Run;
            var item = new MenuItem
            {
                Header = entry.Label,
                Icon = new LucideIcon { Kind = entry.Icon, Size = 16 },
                ToggleType = entry.IsChecked ? MenuItemToggleType.Radio : MenuItemToggleType.None,
                IsChecked = entry.IsChecked
            };
            item.Click += (_, _) => run();
            items.Add(item);
        }

        _menu = new ContextMenu { ItemsSource = items };
        _menu.Open(this);
    }
}
