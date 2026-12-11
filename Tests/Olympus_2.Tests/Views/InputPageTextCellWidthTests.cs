using System.Globalization;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>
/// Free-text cells on an input page (item 26, e.g. the AEC tests' Phantom: 11" x 10" Cu) are wide enough for a typical entry on one
/// line: a text column is at least TextCellMinWidth wide, header and cells alike; a text cell outside a table grows with its text.
/// </summary>
public class InputPageTextCellWidthTests
{
    private static PageCellViewModel Cell(string key, string kind) =>
        new(key, "Phantom", kind, null, null, () => null, _ => { }, () => false);

    private static double Convert(Avalonia.Data.Converters.IValueConverter converter, object value) =>
        (double)converter.Convert(value, typeof(double), null, CultureInfo.InvariantCulture)!;

    [AvaloniaFact]
    public void A_text_column_is_wider_than_a_reading_column_and_its_cells_keep_its_width()
    {
        var text = new PageColumn { Id = "phantom", Label = "Phantom", Kind = PageColumn.Text };
        var reading = new PageColumn { Id = "kvp", Label = "kVp", Kind = PageColumn.Reading };

        var textWidth = Convert(InputPageEntryView.HeaderWidth, text);
        Assert.True(textWidth >= InputPageEntryView.TextCellMinWidth);
        Assert.True(Convert(InputPageEntryView.HeaderWidth, reading) < textWidth);

        var tableCell = Cell(PageKeys.TableCell("aec", "setup", "phantom", 1), PageColumn.Text);
        Assert.Equal(textWidth, Convert(InputPageEntryView.TextCellWidth, tableCell));
    }

    [AvaloniaFact]
    public void A_text_cell_outside_a_table_grows_with_its_text()
    {
        var pageCell = Cell(PageKeys.Cell("aec", "phantom"), PageColumn.Text);
        Assert.True(double.IsNaN(Convert(InputPageEntryView.TextCellWidth, pageCell)));   // no fixed width: MinWidth .. MaxWidth
    }
}
