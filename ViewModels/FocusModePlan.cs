using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// How Focus mode shows the testing dialog (glossary: Focus mode): the whole dialog (Whole page, as before), or one step at a time
/// over the Data Entry tab's tables and the test cards' reading boxes: one table, one row or one reading per step.
/// </summary>
public enum FocusModeLayout
{
    WholePage,
    TablePages,
    RowByRow,
    OneReading,
}

/// <summary>The kind of box a Focus mode field is.</summary>
public enum FocusFieldKind
{
    Reading,
    Choice,
    Text,
    Calculated,
}

/// <summary>
/// The account's Focus mode choices: the layout and the features that can be switched on and off (kept per account in
/// <c>AppSettings</c> "Testing.&lt;user id&gt;.FocusModeOptions" by <see cref="Services.FocusModeStore"/>).
/// </summary>
public sealed record FocusModeOptions
{
    public FocusModeLayout Layout { get; init; } = FocusModeLayout.TablePages;

    /// <summary>The map at the left: input pages and their tables (and the test cards), each with its state and count.</summary>
    public bool ProgressMap { get; init; } = true;

    /// <summary>The results of the tests that read the step's table, at the right.</summary>
    public bool LiveResult { get; init; }

    /// <summary>The walkthrough of the test that reads the step's table, at the left.</summary>
    public bool Walkthrough { get; init; }

    /// <summary>Enter (or a picked choice, or a value from voice or the phone) goes to the next empty box, and to the next step when the step is full.</summary>
    public bool AutoAdvance { get; init; } = true;

    /// <summary>Skip reading (Alt+S): the reading goes to a list that gets its own step at the end.</summary>
    public bool SkipQueue { get; init; }

    /// <summary>A review step at the end: every step with its count, result and failing tests.</summary>
    public bool ReviewPage { get; init; } = true;

    /// <summary>A Now / Next line; = repeats the reading above, Backspace in an empty box goes back.</summary>
    public bool KeyboardRhythm { get; init; }

    /// <summary>A gauge for the reading: the limit band, the reading and the previous test.</summary>
    public bool ToleranceGauge { get; init; }

    /// <summary>A large microphone for the current reading (voice entry).</summary>
    public bool VoiceFirst { get; init; }

    /// <summary>A value that comes from the phone companion moves the steps to the next reading after it.</summary>
    public bool PhoneDrives { get; init; }

    /// <summary>True for a layout that goes step by step (not Whole page).</summary>
    public bool IsStepped => Layout != FocusModeLayout.WholePage;

    private static readonly (string Key, Func<FocusModeOptions, bool> Get, Func<FocusModeOptions, bool, FocusModeOptions> Set)[] Flags =
    {
        ("map", o => o.ProgressMap, (o, v) => o with { ProgressMap = v }),
        ("live", o => o.LiveResult, (o, v) => o with { LiveResult = v }),
        ("walk", o => o.Walkthrough, (o, v) => o with { Walkthrough = v }),
        ("auto", o => o.AutoAdvance, (o, v) => o with { AutoAdvance = v }),
        ("skip", o => o.SkipQueue, (o, v) => o with { SkipQueue = v }),
        ("review", o => o.ReviewPage, (o, v) => o with { ReviewPage = v }),
        ("rhythm", o => o.KeyboardRhythm, (o, v) => o with { KeyboardRhythm = v }),
        ("gauge", o => o.ToleranceGauge, (o, v) => o with { ToleranceGauge = v }),
        ("voice", o => o.VoiceFirst, (o, v) => o with { VoiceFirst = v }),
        ("phone", o => o.PhoneDrives, (o, v) => o with { PhoneDrives = v }),
    };

    private static readonly (FocusModeLayout Layout, string Text)[] Layouts =
    {
        (FocusModeLayout.WholePage, "wholePage"), (FocusModeLayout.TablePages, "tablePages"),
        (FocusModeLayout.RowByRow, "rowByRow"), (FocusModeLayout.OneReading, "oneReading"),
    };

    /// <summary>The stored text: "layout=tablePages;map=1;live=0;…".</summary>
    public string ToText() =>
        "layout=" + Layouts.First(l => l.Layout == Layout).Text + ";" +
        string.Join(";", Flags.Select(f => f.Key + "=" + (f.Get(this) ? "1" : "0")));

    /// <summary>Reads <see cref="ToText"/>; anything missing or not known keeps its default.</summary>
    public static FocusModeOptions Parse(string? text)
    {
        var options = new FocusModeOptions();
        foreach (var part in (text ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pair = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2) continue;
            if (pair[0] == "layout")
            {
                foreach (var (layout, name) in Layouts)
                    if (string.Equals(name, pair[1], StringComparison.OrdinalIgnoreCase)) options = options with { Layout = layout };
                continue;
            }
            foreach (var flag in Flags)
                if (flag.Key == pair[0] && pair[1] is "0" or "1") options = flag.Set(options, pair[1] == "1");
        }
        return options;
    }
}

/// <summary>
/// One box Focus mode shows: an input page cell or a test card's reading, read and written through its own view model, so a
/// value typed here is checked and evaluated as if typed in the dialog.
/// </summary>
public sealed partial class FocusField : ObservableObject
{
    private readonly Func<string?> _read;
    private readonly Action<string?> _write;
    private readonly Func<bool> _canEdit;
    private readonly INotifyPropertyChanged? _notifier;
    private readonly string _property;

    public FocusField(string key, string column, string row, string unit, FocusFieldKind kind, IReadOnlyList<string>? items,
        Func<string?> read, Action<string?> write, Func<bool> canEdit, object? source = null,
        INotifyPropertyChanged? notifier = null, string property = "")
    {
        Key = key; Column = column; Row = row; Unit = unit; Kind = kind; Items = items ?? Array.Empty<string>();
        _read = read; _write = write; _canEdit = canEdit; Source = source; _notifier = notifier; _property = property;
        _last = read();
        if (_notifier is not null) _notifier.PropertyChanged += SourceChanged;
    }

    /// <summary>A page cell of the Data Entry tab.</summary>
    public static FocusField ForCell(PageCellViewModel cell, string column, string row) =>
        new(cell.Key, column, row, cell.Unit,
            cell.IsCalculated ? FocusFieldKind.Calculated : cell.IsChoice ? FocusFieldKind.Choice : cell.IsText ? FocusFieldKind.Text : FocusFieldKind.Reading,
            cell.Items, () => cell.Text, v => cell.Text = v, () => cell.CanEdit, cell, cell, nameof(PageCellViewModel.Text));

    /// <summary>A reading box of a test card.</summary>
    public static FocusField ForReading(ReadingViewModel reading, string column) =>
        new(reading.Input.Entry.Definition.Id + "|" + reading.Input.Input.Id + "#" + reading.Index.ToString(CultureInfo.InvariantCulture),
            column, reading.Input.LabelWithUnit, string.Empty, FocusFieldKind.Reading, null,
            () => reading.Value, v => reading.Value = v, () => reading.CanEdit, reading, reading, nameof(ReadingViewModel.Value));

    /// <summary>The page key or "test|input#n"; the same box gives the same key after a rebuild.</summary>
    public string Key { get; }

    /// <summary>The column title ("Measured").</summary>
    public string Column { get; }

    /// <summary>The row label ("80 kVp"; a card's input).</summary>
    public string Row { get; }

    public string Unit { get; }
    public FocusFieldKind Kind { get; }
    public IReadOnlyList<string> Items { get; }

    /// <summary>The page cell or reading view model behind the box.</summary>
    public object? Source { get; }

    public bool IsEntry => Kind != FocusFieldKind.Calculated;
    public bool IsChoice => Kind == FocusFieldKind.Choice;
    public bool IsTextBox => Kind is FocusFieldKind.Reading or FocusFieldKind.Text;
    public bool IsCalculated => Kind == FocusFieldKind.Calculated;
    public bool CanEdit => IsEntry && _canEdit();
    public bool IsEmpty => string.IsNullOrWhiteSpace(Text);

    /// <summary>"Measured (kVp)".</summary>
    public string Prompt => Unit.Length > 0 ? $"{Column} ({Unit})" : Column;

    /// <summary>"80 kVp → Measured (kVp)".</summary>
    public string Description => Row.Length > 0 ? $"{Row} → {Prompt}" : Prompt;

    public string? Text
    {
        get => _read();
        set
        {
            if (!CanEdit || string.Equals(value, _read(), StringComparison.Ordinal)) return;
            _writing = true;
            try { _write(value); }
            finally { _writing = false; }
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    /// <summary>A choice box's pick (null while the stored value is not in the list).</summary>
    public string? SelectedChoice
    {
        get => Items.Contains(Text ?? string.Empty) ? Text : null;
        set
        {
            if (value is null) return;
            Text = value;
            Committed?.Invoke(this);
        }
    }

    /// <summary>The box Focus mode has put the keyboard in.</summary>
    [ObservableProperty] private bool _isCurrent;

    /// <summary>On the skipped list (Skip reading).</summary>
    [ObservableProperty] private bool _isSkipped;

    /// <summary>The value changed from elsewhere (the dialog, voice entry, the phone companion).</summary>
    public event Action<FocusField>? ChangedOutside;

    /// <summary>A choice was picked (a commit, as Enter is for a text box).</summary>
    public event Action<FocusField>? Committed;

    private bool _writing;

    private void SourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != _property) return;
        var now = _read();
        var changed = !string.Equals(now, _last, StringComparison.Ordinal);
        _last = now;
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(SelectedChoice));
        // A page refresh tells every cell "Text changed": only a real change made somewhere else counts.
        if (changed && !_writing) ChangedOutside?.Invoke(this);
    }

    private string? _last;

    /// <summary>Stops listening to the view model behind the box (Focus mode closed or rebuilt).</summary>
    public void Detach()
    {
        if (_notifier is not null) _notifier.PropertyChanged -= SourceChanged;
    }
}

/// <summary>A column of a Focus mode table: its title and unit.</summary>
public sealed record FocusColumn(string Title, string Unit)
{
    public bool HasUnit => Unit.Length > 0;
}

/// <summary>A row of a Focus mode table: its label and one box per column (null where the row has no box).</summary>
public sealed record FocusRow(string Label, IReadOnlyList<FocusField?> Cells)
{
    public IEnumerable<FocusField> EntryFields => Cells.Where(c => c is { IsEntry: true }).Select(c => c!);
}

/// <summary>
/// A page table, a page's cells, or a test card's reading boxes: what Focus mode's Table pages layout shows as one step.
/// </summary>
public sealed class FocusGroup
{
    public FocusGroup(string id, string pageName, string title, IReadOnlyList<FocusColumn> columns, IReadOnlyList<FocusRow> rows,
        bool downColumns, IReadOnlyList<string> tests, bool isCard = false)
    {
        Id = id; PageName = pageName; Title = title; Columns = columns; Rows = rows; DownColumns = downColumns; Tests = tests; IsCard = isCard;
    }

    public string Id { get; }

    /// <summary>The input page's name (a card's section).</summary>
    public string PageName { get; }

    public string Title { get; }
    public IReadOnlyList<FocusColumn> Columns { get; }
    public IReadOnlyList<FocusRow> Rows { get; }

    /// <summary>Enter goes down a column before the next column (a page table, as on the Data Entry tab); else across a row (a card).</summary>
    public bool DownColumns { get; }

    /// <summary>The ids of the tests that read it ("Used by").</summary>
    public IReadOnlyList<string> Tests { get; }

    public bool IsCard { get; }

    /// <summary>The boxes to fill, in Enter order.</summary>
    public IReadOnlyList<FocusField> EntryFields
    {
        get
        {
            if (!DownColumns) return Rows.SelectMany(r => r.EntryFields).ToList();
            var list = new List<FocusField>();
            for (var c = 0; c < Columns.Count; c++)
                foreach (var row in Rows)
                    if (c < row.Cells.Count && row.Cells[c] is { IsEntry: true } box) list.Add(box);
            return list;
        }
    }

    public int Filled => EntryFields.Count(f => !f.IsEmpty);
    public int Total => EntryFields.Count;

    /// <summary>The box one row up in the same column (cards: the reading before in the same row); null at the top.</summary>
    public FocusField? Above(FocusField field)
    {
        for (var r = 0; r < Rows.Count; r++)
            for (var c = 0; c < Rows[r].Cells.Count; c++)
            {
                if (!ReferenceEquals(Rows[r].Cells[c], field)) continue;
                if (!DownColumns) return c > 0 ? Rows[r].Cells[c - 1] : null;
                return r > 0 && c < Rows[r - 1].Cells.Count ? Rows[r - 1].Cells[c] : null;
            }
        return null;
    }
}

/// <summary>What one Focus mode step shows.</summary>
public enum FocusStepKind
{
    Table,
    Row,
    Reading,
    Skipped,
    Review,
    Done,
}

/// <summary>One step of Focus mode: a table, a row of one, one reading, the skipped readings, or the review at the end.</summary>
public sealed record FocusStep(FocusStepKind Kind, FocusGroup? Group = null, int Row = -1, FocusField? Field = null)
{
    /// <summary>The boxes this step fills, in Enter order (the skipped list is the view model's).</summary>
    public IReadOnlyList<FocusField> Fields => Kind switch
    {
        FocusStepKind.Table => Group!.EntryFields,
        FocusStepKind.Row => Group!.Rows[Row].EntryFields.ToList(),
        FocusStepKind.Reading => new[] { Field! },
        _ => Array.Empty<FocusField>(),
    };

    public bool Contains(FocusField field) => Fields.Any(f => ReferenceEquals(f, field));
}

/// <summary>Builds Focus mode's steps from the groups (pure: no dialog, no database).</summary>
public static class FocusModePlan
{
    /// <summary>
    /// The steps of a layout: Table pages one per group; Row by row one per row that has a box to fill; One reading one per box,
    /// in Enter order. Then the skipped readings (Skip and come back), then the review (or a plain end).
    /// </summary>
    public static IReadOnlyList<FocusStep> Steps(IReadOnlyList<FocusGroup> groups, FocusModeOptions options)
    {
        var steps = new List<FocusStep>();
        foreach (var group in groups.Where(g => g.Total > 0))
        {
            switch (options.Layout)
            {
                case FocusModeLayout.RowByRow:
                    for (var r = 0; r < group.Rows.Count; r++)
                        if (group.Rows[r].EntryFields.Any()) steps.Add(new FocusStep(FocusStepKind.Row, group, r));
                    break;
                case FocusModeLayout.OneReading:
                    steps.AddRange(group.EntryFields.Select(f => new FocusStep(FocusStepKind.Reading, group, RowOf(group, f), f)));
                    break;
                default:
                    steps.Add(new FocusStep(FocusStepKind.Table, group));
                    break;
            }
        }
        if (options.SkipQueue) steps.Add(new FocusStep(FocusStepKind.Skipped));
        steps.Add(new FocusStep(options.ReviewPage ? FocusStepKind.Review : FocusStepKind.Done));
        return steps;
    }

    /// <summary>The row index of a box in its group (-1 when it isn't there).</summary>
    public static int RowOf(FocusGroup group, FocusField field)
    {
        for (var r = 0; r < group.Rows.Count; r++)
            if (group.Rows[r].Cells.Any(c => ReferenceEquals(c, field))) return r;
        return -1;
    }

    /// <summary>The step that holds a box (-1 when none does).</summary>
    public static int StepOf(IReadOnlyList<FocusStep> steps, FocusField field)
    {
        for (var i = 0; i < steps.Count; i++)
            if (steps[i].Kind is FocusStepKind.Table or FocusStepKind.Row or FocusStepKind.Reading && steps[i].Contains(field)) return i;
        return -1;
    }

    /// <summary>The first step of a group (-1 when none).</summary>
    public static int StepOf(IReadOnlyList<FocusStep> steps, FocusGroup group)
    {
        for (var i = 0; i < steps.Count; i++)
            if (ReferenceEquals(steps[i].Group, group)) return i;
        return -1;
    }
}
