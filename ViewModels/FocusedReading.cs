using System;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// The focused reading (glossary): the reading box or input page reading cell of an open testing dialog that was focused
/// last, where Send to reading enters a measurement. Exactly one of <see cref="Reading"/> and <see cref="Cell"/> is set;
/// <see cref="Page"/> goes with <see cref="Cell"/>.
/// </summary>
public sealed record FocusedReading(TestSessionEditorViewModel Session, ReadingViewModel? Reading, InputPageViewModel? Page, PageCellViewModel? Cell)
{
    /// <summary>A reading box of a test card.</summary>
    public FocusedReading(TestSessionEditorViewModel session, ReadingViewModel reading) : this(session, reading, null, null) { }

    /// <summary>A reading cell of an input page.</summary>
    public FocusedReading(TestSessionEditorViewModel session, InputPageViewModel page, PageCellViewModel cell) : this(session, null, page, cell) { }

    /// <summary>True while a value can be entered there: the dialog is open and editable, the box or cell takes a number.</summary>
    public bool CanFill => !Session.IsClosed && Session.CanEdit &&
                           (Reading is { } r ? r.CanEdit && r.Input.IsNumeric : Cell is { IsReading: true, CanEdit: true });

    /// <summary>The measurement unit of the reading, or null.</summary>
    public string? Unit => Reading is { } r ? r.Input.Unit : Cell?.Unit;

    /// <summary>
    /// Where the value goes, for the viewer's tooltip and status: "CT number accuracy › Water, reading 2" for a reading box,
    /// "Kilovoltage › Readings row 3 › kVp" for a table cell, "Kilovoltage › Set kVp" for a page cell.
    /// </summary>
    public string Description
    {
        get
        {
            if (Reading is { } r)
                return $"{r.Input.Entry.Name} › {r.Input.Label}" + (r.Input.IsMultiReading ? $", reading {r.Index}" : string.Empty);
            if (Page is not { } page || Cell is not { } cell) return string.Empty;
            if (PageKeys.TryParse(cell.Key, out var key) && key.Table is { } tableId && key.Row is { } row &&
                page.Tables.FirstOrDefault(t => t.Definition.Id == tableId) is { } table && row >= 1 && row <= table.Rows.Count)
                return $"{page.Name} › {table.Label} row {table.Rows[row - 1].Label} › {cell.Label}";
            return $"{page.Name} › {cell.Label}";
        }
    }

    /// <summary>Enters <paramref name="text"/> in the box or cell (as if typed).</summary>
    internal void Fill(string text)
    {
        if (Reading is { } r) r.Value = text;
        else if (Cell is { } cell) cell.Text = text;
    }
}

/// <summary>What one Send to reading did: the text entered, where, and where the next send goes (null after the last reading).</summary>
public sealed record ReadingSent(string Text, FocusedReading Filled, FocusedReading? Next);

/// <summary>
/// The app-wide focused reading (glossary: Send to reading). The testing dialog sets it when a reading box or reading cell
/// gets the keyboard focus and clears it when it closes; the DICOM Viewer (page, side panel window or viewer window) reads it
/// to send a measurement there. <see cref="Shared"/> is the app's one; tests make their own.
/// </summary>
public sealed class FocusedReadingService
{
    public const string NoReadingTip = "Click a reading in the testing dialog first";

    /// <summary>The one the app uses.</summary>
    public static FocusedReadingService Shared { get; } = new();

    /// <summary>The focused reading, or null when no testing dialog is open or none of its readings was focused.</summary>
    public FocusedReading? Current { get; private set; }

    /// <summary>Raised when <see cref="Current"/> changes (UI thread).</summary>
    public event Action? Changed;

    /// <summary>True when a send would enter its value somewhere.</summary>
    public bool CanSend => Current is { CanFill: true };

    /// <summary>The send action's tooltip: where the value goes, or why it can't be sent.</summary>
    public string Tip => Current is { CanFill: true } target ? $"Send to {target.Description}" : NoReadingTip;

    /// <summary>Makes <paramref name="reading"/> the focused reading (null clears it).</summary>
    public void Focus(FocusedReading? reading)
    {
        if (Equals(Current, reading)) return;
        Current = reading;
        Changed?.Invoke();
    }

    /// <summary>Clears the focused reading when it belongs to <paramref name="session"/> (the dialog closed).</summary>
    public void Clear(TestSessionEditorViewModel session)
    {
        if (Current is { } c && ReferenceEquals(c.Session, session)) Focus(null);
    }

    /// <summary>
    /// Enters <paramref name="value"/> in the focused reading, notes <paramref name="source"/> in the dialog's message
    /// ("From DICOM: …", or <paramref name="origin"/> for another sender), then moves on to the next reading as Enter does, so the next send fills that one. Null when
    /// nothing is focused or the reading can't take a value.
    /// </summary>
    public ReadingSent? Send(double value, string source, string origin = "From DICOM")
    {
        if (Current is not { CanFill: true } target) return null;
        var text = value.ToString(CultureInfo.CurrentCulture);
        target.Fill(text);
        var next = target.Session.NextAfter(target);
        target.Session.InfoMessage = $"Entered {text} in {target.Description}. {origin}: {source}";
        Focus(next);
        var sent = new ReadingSent(text, target, next);
        target.Session.OnReadingSent(sent);
        return sent;
    }
}
