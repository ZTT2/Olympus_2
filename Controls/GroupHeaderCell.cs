using Avalonia.Controls;
using Avalonia.Layout;

namespace Olympus_2.Controls;

/// <summary>
///     Builds the first-column cell of a grouped list: a <c>Border.GroupHeader</c> band (Styles/Controls.axaml) for
///     a group header row, plain text for an item row.
/// </summary>
public static class GroupHeaderCell
{
    public const string HeaderClass = "GroupHeader";

    public static Control Create(string? text, bool isHeader)
    {
        var label = new TextBlock { Text = text ?? string.Empty, VerticalAlignment = VerticalAlignment.Center };
        if (!isHeader) return label;

        var band = new Border { Child = label };
        band.Classes.Add(HeaderClass);
        return band;
    }
}
