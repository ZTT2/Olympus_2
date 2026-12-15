using System;
using System.Linq;

namespace Olympus_2.ViewModels;

// The testing dialog's focused reading, where the DICOM Viewer's Send to reading enters a measurement (glossary: Send to reading).
public partial class TestSessionEditorViewModel
{
    /// <summary>The app-wide focused reading this dialog sets and clears; tests give their own.</summary>
    public FocusedReadingService FocusedReadings { get; set; } = FocusedReadingService.Shared;

    /// <summary>A reading box got the keyboard focus (the view calls this): a numeric box of an editable dialog becomes the focused reading.</summary>
    public void ReadingFocused(ReadingViewModel reading)
    {
        TestWorkedOn(reading.Input.Entry);
        if (IsClosed || !CanEdit || !reading.Input.IsNumeric) return;
        FocusedReadings.Focus(new FocusedReading(this, reading));
    }

    /// <summary>An input page cell got the keyboard focus (the view calls this): a reading cell of an editable dialog becomes the focused reading.</summary>
    public void PageCellFocused(PageCellViewModel cell)
    {
        if (IsClosed || !CanEdit || !cell.IsReading || cell.IsReadOnly) return;
        if (InputPages.FirstOrDefault(p => p.Owns(cell)) is not { } page) return;
        TestOfCellWorkedOn(page, cell);
        FocusedReadings.Focus(new FocusedReading(this, page, cell));
    }

    /// <summary>
    /// The reading after <paramref name="current"/>, as Enter moves: the next numeric reading box (skipping checklist items and tests
    /// marked Not performed), or the next reading cell of the same input page. Null after the last one.
    /// </summary>
    internal FocusedReading? NextAfter(FocusedReading current)
    {
        if (current.Reading is { } reading)
        {
            var next = NextReading(reading);
            while (next is { Input.IsNumeric: false }) next = NextReading(next);
            return next is null ? null : new FocusedReading(this, next);
        }
        return current.Page is { } page && current.Cell is { } cell && page.NextReadingCell(cell) is { } nextCell
            ? new FocusedReading(this, page, nextCell)
            : null;
    }

    /// <summary>Raised after Send to reading entered a value, so the view can move its keyboard focus to the next reading.</summary>
    public event Action<ReadingSent>? SentToReading;

    internal void OnReadingSent(ReadingSent sent) => SentToReading?.Invoke(sent);
}
