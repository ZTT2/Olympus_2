using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Lists;
using Olympus_2.Services;

namespace Olympus_2.Controls;

// Lists that are not grids (a list of cards, tiles): the list gives its own columns (QOL Q3, Q54).
public sealed partial class ListTools
{
    /// <summary>The list's own columns and rows, for a list that is not a <see cref="TreeDataGrid"/>: set on the list control (a list box, or a panel holding it).</summary>
    public static readonly AttachedProperty<IListSnapshotSource?> SourceProperty =
        AvaloniaProperty.RegisterAttached<ListTools, Control, IListSnapshotSource?>("Source");

    private static readonly AttachedProperty<bool> SourceHookedProperty =
        AvaloniaProperty.RegisterAttached<ListTools, Control, bool>("SourceHooked");

    public static IListSnapshotSource? GetSource(Control control) => control.GetValue(SourceProperty);
    public static void SetSource(Control control, IListSnapshotSource? value) => control.SetValue(SourceProperty, value);

    static partial void RegisterSource()
    {
        SourceProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            if (e.NewValue is null || control.GetValue(SourceHookedProperty)) return;
            control.SetValue(SourceHookedProperty, true);
            control.AddHandler(InputElement.KeyDownEvent, OnSourceKeyDown, RoutingStrategies.Tunnel);
            control.AddHandler(InputElement.KeyDownEvent, OnScheduleKey, RoutingStrategies.Tunnel);
        });
    }

    private static void OnSourceKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || sender is not Control control || e.KeyModifiers != KeyModifiers.Control || e.Source is TextBox) return;
        if (e.Key == Key.C)
        {
            e.Handled = true;
            _ = CopySourceAsync(control);
        }
        else if (e.Key == Key.P)
        {
            e.Handled = true;
            _ = PrintAsync(control, SnapshotOf(control, selectedOnly: false));
        }
    }

    /// <summary>The list's snapshot: the selected items' rows (a list box's selection) or all rows.</summary>
    internal static ListSnapshot? SnapshotOf(Control control, bool selectedOnly)
    {
        if (GetSource(control) is not { } source) return null;
        var selected = selectedOnly && control is ListBox box ? box.SelectedItems?.Cast<object>().ToList() ?? [] : [];
        return source.SnapshotList(selected);
    }

    internal static async Task CopySourceAsync(Control control)
    {
        try
        {
            if (SnapshotOf(control, selectedOnly: true) is not { } list || TopLevel.GetTopLevel(control)?.Clipboard is not { } clipboard) return;
            await CopyToClipboardAsync(clipboard, list);
            UserNotices.Info("Copy", ListClipboardText.CopiedText(list.Rows.Count));
        }
        catch (Exception e)
        {
            LogService.Error("Copying the list failed", e);
            UserNotices.Warn("Copy", "Could not copy the list.");
        }
    }

    /// <summary>Saves <paramref name="list"/> as a PDF on the practice letterhead; a save dialog asks where.</summary>
    internal static async Task PrintAsync(Control anchor, ListSnapshot? list)
    {
        if (list is null) return;
        try
        {
            var saved = await ExportService.SaveAsync(anchor, "Save the list as a PDF", ListPdfService.FileName(list), ExportService.PdfFile,
                () => Task.Run(() => ListPdfService.GeneratePdf(list, PracticeBrandManager.LoadLetterhead())));
            if (saved is not null) UserNotices.Info("Print", $"Saved {list.RowCountText} of {list.Title}: {saved}");
        }
        catch (Exception e)
        {
            LogService.Error("Printing the list failed", e);
            UserNotices.Warn("Print", "Could not save the list as a PDF.");
        }
    }
}
