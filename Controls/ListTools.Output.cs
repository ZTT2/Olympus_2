using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Lists;
using Olympus_2.Services;

namespace Olympus_2.Controls;

// Copy (Q3) and Print (Q54) of the list as it is shown.
public sealed partial class ListTools
{
    /// <summary>
    /// The list as shown now: its title, filters in words (the page's filter bar, then the column filters), the sort levels, the
    /// headers and the rows as text. Null when the grid has no source this can read.
    /// </summary>
    public static ListSnapshot? Snapshot(TreeDataGrid grid, bool selectedOnly, out bool anySelected)
    {
        anySelected = false;
        if (StateOf(grid) is not { Adapter: { } adapter } state) return null;
        var rows = adapter.ShownRows(selectedOnly, out anySelected);
        var filters = new List<string>();
        if (state.FilterBar is { } bar) filters.AddRange(bar.Describe());
        filters.AddRange(state.Filters.Describe(state.Filters.Columns.ToDictionary(
            c => c, c => (IReadOnlyList<string>)state.Filters.KeptValues(c)!.OrderBy(v => v, StringComparer.CurrentCultureIgnoreCase).ToList())));
        return new ListSnapshot(state.TitleText, adapter.Headers, rows) { Filters = filters, NamesFilters = state.FilterBar is not null, Sort = state.Sort.ToLevels() };
    }

    /// <summary>The platform's name of the clipboard's HTML format, with how its text is written (Windows wants CF_HTML).</summary>
    private static (DataFormat<byte[]> Format, Func<string, string> Wrap) HtmlFormat() =>
        OperatingSystem.IsWindows() ? (DataFormat.CreateBytesPlatformFormat("HTML Format"), ListClipboardText.CfHtml)
        : OperatingSystem.IsMacOS() ? (DataFormat.CreateBytesPlatformFormat("public.html"), html => html)
        : (DataFormat.CreateBytesPlatformFormat("text/html"), html => html);

    /// <summary>Puts <paramref name="list" /> on the clipboard as an HTML table and as tab-separated text.</summary>
    public static async Task CopyToClipboardAsync(IClipboard clipboard, ListSnapshot list)
    {
        var item = new DataTransferItem();
        item.SetText(ListClipboardText.Tsv(list));
        var (format, wrap) = HtmlFormat();
        item.Set(format, Encoding.UTF8.GetBytes(wrap(ListClipboardText.HtmlTable(list))));
        var data = new DataTransfer();
        data.Add(item);
        await clipboard.SetDataAsync(data);
    }

    /// <summary>Ctrl+C: copies the selected rows (all shown rows when none is selected) with headers. Returns the rows copied.</summary>
    internal static async Task<int> CopyAsync(TreeDataGrid grid)
    {
        try
        {
            if (Snapshot(grid, selectedOnly: true, out _) is not { } list) return 0;
            if (TopLevel.GetTopLevel(grid)?.Clipboard is not { } clipboard) return 0;
            await CopyToClipboardAsync(clipboard, list);
            UserNotices.Info("Copy", ListClipboardText.CopiedText(list.Rows.Count));
            return list.Rows.Count;
        }
        catch (Exception e)
        {
            LogService.Error("Copying the list failed", e);
            UserNotices.Warn("Copy", "Could not copy the list.");
            return 0;
        }
    }

    /// <summary>Ctrl+P: saves the list as shown (all shown rows) as a PDF on the practice letterhead.</summary>
    internal static Task PrintAsync(TreeDataGrid grid) => PrintAsync(grid, Snapshot(grid, selectedOnly: false, out _));
}

public sealed partial class ListTools
{
    /// <summary>Ctrl+Shift+E: schedules the list as shown (QoL Q80): its words, not its rows; each run reads the rows again.</summary>
    internal static void ScheduleList(ListSnapshot? list, Control? from = null)
    {
        if (list is null) return;
        // The window's own dialog host: the dialog opens over the page, and nothing is scheduled until the user presses Save in it.
        var dialog = (from is null ? null : TopLevel.GetTopLevel(from)?.DataContext as Olympus_2.ViewModels.MainViewModel)?.Dialog;
        var problem = dialog is null ? "Open Olympus's window first." : Olympus_2.ViewModels.ScheduleExportViewModel.OpenForList(dialog, list);
        if (problem is not null) UserNotices.Info("Schedule this list", problem);
    }
}
