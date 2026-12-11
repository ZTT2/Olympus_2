using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// Data Entry from the phone companion (item 23): the session's input pages (the Data Entry tab) go to the phone with their tables
// and cells; a value typed there goes into the page cell through the cell's own path (Text, as if typed here), so it is checked
// the same way (a reading must be a number, a choice one of its items, text at most 1,000 characters) and undoable.
public partial class TestSessionEditorViewModel
{
    /// <summary>The input pages the phone shows: the ones on the Data Entry tab.</summary>
    private List<PhonePage> PhonePages() => DataEntryPages.Select(PhonePageOf).ToList();

    private static PhonePage PhonePageOf(InputPageViewModel page) =>
        new(page.Definition.Id, page.Name, page.IsReadOnly,
            page.Tables.Select(t => new PhoneTable(t.Label, t.RowLabel,
                t.Columns.Select(c => string.IsNullOrWhiteSpace(c.Unit) ? c.Label ?? c.Id : $"{c.Label ?? c.Id} ({c.Unit})").ToList(),
                t.Rows.Select(r => new PhoneTableRow(r.Label, r.Cells.Select(PhoneCellOf).ToList())).ToList())).ToList(),
            page.Cells.Select(PhoneCellOf).ToList());

    private static PhoneCell PhoneCellOf(PageCellViewModel c) =>
        new(c.Key, c.Label, c.Kind, string.IsNullOrWhiteSpace(c.Unit) ? null : c.Unit, c.Text, c.HasError ? c.Error : null,
            c.IsChoice ? c.Items : Array.Empty<string>(), c.CanEdit);

    /// <summary>A value typed on the phone for an input page cell, put in the cell as if typed here.</summary>
    internal PhoneCellFillResult PhoneFillCell(PhoneCellFill fill)
    {
        if (IsClosed) return new(false, PhoneCompanionServer.ClosedMessage, null);
        if (!CanEdit) return new(false, "This test can't be changed.", null);
        var page = DataEntryPages.FirstOrDefault(p => p.KnownKey(fill.Key ?? string.Empty));
        var cell = page?.Tables.SelectMany(t => t.Rows).SelectMany(r => r.Cells).Concat(page.Cells)
            .FirstOrDefault(c => string.Equals(c.Key, fill.Key, StringComparison.Ordinal));
        if (page is null || cell is null) return new(false, "That cell isn't on this test's input pages.", null);
        if (!cell.CanEdit) return new(false, $"{cell.Label} can't be changed here.", PhonePageOf(page));
        var value = string.IsNullOrWhiteSpace(fill.Value) ? null : fill.Value.Trim();
        cell.Text = value;
        if (cell.HasDraft)
        {
            cell.Leave();   // refused: the cell keeps what it had
            var why = cell.IsReading ? $"\"{value}\" isn't a number." : cell.IsChoice ? $"choose {string.Join(", ", cell.Items)}." : "not saved.";
            return new(false, $"{cell.Label}: {why}", PhonePageOf(page));
        }
        cell.Leave();
        var message = value is null ? $"{cell.Label}: cleared." : $"{cell.Label}: {cell.Text}.";
        PhoneStatus = "From the phone: " + message;
        return new(true, message, PhonePageOf(page));
    }
}
