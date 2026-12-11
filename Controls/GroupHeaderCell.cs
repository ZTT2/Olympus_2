using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Olympus_2.Controls;

/// <summary>
///     Builds the first-column cell of a grouped list: a <c>Border.GroupHeader</c> band (Styles/Controls.axaml) for
///     a group header row, plain text for an item row. The cell also marks its grid row with the
///     <c>GroupHeaderRow</c> class (or clears it, since rows are reused as the list scrolls), so the header's
///     background bar runs the full width of the table and not only under the first column.
/// </summary>
public static class GroupHeaderCell
{
    public const string HeaderClass = "GroupHeader";

    /// <summary>The class set on the <c>TreeDataGridRow</c> of a group header.</summary>
    public const string HeaderRowClass = "GroupHeaderRow";

    /// <param name="wrapItem">An item row's text wraps onto more lines instead of being trimmed.</param>
    public static Control Create(string? text, bool isHeader, bool wrapItem = false)
    {
        var label = new TextBlock { Text = text ?? string.Empty, VerticalAlignment = VerticalAlignment.Center };
        if (!isHeader && wrapItem)
        {
            label.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            label.AttachedToVisualTree += (_, _) => MarkRow(label, false);
            return label;
        }
        if (!isHeader)
        {
            // An item row's text stays in its column: trimmed, with the whole text on hover
            label.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            if (!string.IsNullOrWhiteSpace(text)) ToolTip.SetTip(label, text);
            label.AttachedToVisualTree += (_, _) => MarkRow(label, false);
            return label;
        }

        var band = new Border { Child = label };
        band.Classes.Add(HeaderClass);
        band.AttachedToVisualTree += (_, _) => MarkRow(band, true);
        return band;
    }

    private static void MarkRow(Visual cell, bool isHeader)
    {
        // The header's text may run past the first column (it has the row to itself), so its cell must not clip it.
        foreach (var ancestor in cell.GetVisualAncestors())
        {
            if (ancestor is TreeDataGridCell gridCell) gridCell.ClipToBounds = !isHeader;
            if (ancestor is not TreeDataGridRow row) continue;
            row.Classes.Set(HeaderRowClass, isHeader);
            break;
        }
    }
}
