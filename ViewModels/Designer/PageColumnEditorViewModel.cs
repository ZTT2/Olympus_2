using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.ViewModels;

/// <summary>Edits one input page column (E§4.3): kind-specific fields, choice items, per-row defaults and the stat tick. It writes straight into the <see cref="PageColumn"/> it wraps.</summary>
public partial class PageColumnEditorViewModel : ViewModelBase
{
    public const int MaxItems = 50;
    public const int MaxItemLength = 60;

    private readonly PageColumn _column;
    private readonly PageTable? _table;
    private readonly SuitePage? _page;
    private readonly Func<ValidationContext>? _formulaContext;
    private readonly PageColumn? _published;
    private readonly PageColumn? _base;
    private readonly Action? _changed;
    private bool _statTickLocal;
    private string _notice = string.Empty;

    /// <summary>Wraps <paramref name="column"/>. Everything after it is optional. <paramref name="table"/> and <paramref name="page"/> give the stat tick and, without <paramref name="formulaContext"/>, a formula context of this page only; <paramref name="formulaContext"/> is the page editor's context for the column (<see cref="PageEditorViewModel.FormulaContextFor"/>); <paramref name="publishedColumn"/> is the same column in the last published version (id lock, W512); <paramref name="baseColumn"/> is the column of the layer below (<see cref="BaseValueText"/>); <paramref name="changed"/> runs after every edit.</summary>
    public PageColumnEditorViewModel(PageColumn column, PageTable? table = null, SuitePage? page = null,
        Func<ValidationContext>? formulaContext = null, PageColumn? publishedColumn = null, PageColumn? baseColumn = null, Action? changed = null)
    {
        _column = column; _table = table; _page = page; _formulaContext = formulaContext; _published = publishedColumn; _base = baseColumn; _changed = changed;
        _statTickLocal = column.Kind == PageColumn.Reading;
        Items = new ObservableCollection<string>(column.Items ?? new List<string>());
    }

    public PageColumn Column => _column;

    /// <summary>The kind: reading, calculated, choice or text. Set when the column is created; it is the column's identity (S420).</summary>
    public string Kind => _column.Kind;
    public string Id => _column.Id;

    /// <summary>Always false: a kind never changes after creation. <see cref="TrySetKind"/> explains why.</summary>
    public bool CanChangeKind => false;

    public bool TrySetKind(string kind)
    {
        if (kind == _column.Kind) return true;
        Notice = "The kind of a column cannot change. Remove the column and add a new one.";
        return false;
    }

    public string Notice { get => _notice; private set => SetProperty(ref _notice, value); }

    public bool IsReading => Kind == PageColumn.Reading;
    public bool IsCalculated => Kind == PageColumn.Calculated;
    public bool IsChoice => Kind == PageColumn.Choice;
    public bool IsText => Kind == PageColumn.Text;
    public bool CanEditUnit => Kind is PageColumn.Reading or PageColumn.Calculated;
    public bool CanEditDecimals => IsCalculated;
    public bool CanEditFormula => IsCalculated;
    public bool CanStatTick => IsReading;

    /// <summary>True when a published version has this column: the id then never changes. Before the first publish the id is free.</summary>
    public bool IsIdLocked => _published is not null;

    public string Label
    {
        get => _column.Label ?? string.Empty;
        set { var v = Blank(value); if (v == _column.Label) return; _column.Label = v; Raise(nameof(Label)); }
    }

    public string? Unit
    {
        get => _column.Unit;
        set { if (!CanEditUnit) return; var v = Blank(value); if (v == _column.Unit) return; _column.Unit = v; Raise(nameof(Unit)); }
    }

    public int? Decimals
    {
        get => _column.Decimals;
        set { if (!CanEditDecimals || value == _column.Decimals) return; _column.Decimals = value; Raise(nameof(Decimals)); }
    }

    public string? Formula
    {
        get => _column.Formula;
        set { if (!CanEditFormula) return; var v = Blank(value); if (v == _column.Formula) return; _column.Formula = v; Raise(nameof(Formula)); RefreshFormulaContext(); }
    }

    /// <summary>Raises the formula, its context and its error text again after the table editor wrote the formula into the model (<see cref="PageTableEditorViewModel.SetFormula"/>).</summary>
    internal void RefreshFormula() { OnPropertyChanged(nameof(Formula)); OnPropertyChanged(nameof(BaseValueText)); RefreshFormulaContext(); }

    /// <summary>Raises the context and the error text again: the page editor dropped its cached context after an edit.</summary>
    internal void RefreshFormulaContext() { OnPropertyChanged(nameof(FormulaContext)); OnPropertyChanged(nameof(FormulaProblemText)); }

    /// <summary>What the formula editor checks a calculated column against: the page editor's context (the suite's pages, constants, tests and unit attributes), else this page alone. Null for other kinds.</summary>
    public ValidationContext? FormulaContext => !IsCalculated ? null : _formulaContext?.Invoke() ?? PageOnlyContext();

    // Without a page editor: this page, no constants, tests or unit attributes.
    private ValidationContext PageOnlyContext()
    {
        var pages = _page is null ? new List<SuitePage>() : new List<SuitePage> { _page };
        var contexts = PageContext.From(pages);
        PageTableContext? table = null;
        if (_page is not null && _table is not null) contexts[_page.Id].Tables.TryGetValue(_table.Id, out table);
        return new ValidationContext(FormulaPart.PageColumn, _page?.Test ?? string.Empty, Array.Empty<string>(), Array.Empty<string>(),
            new Dictionary<string, bool>(StringComparer.Ordinal)) { Pages = contexts, Table = table };
    }

    /// <summary>The first formula error as "code message", or empty.</summary>
    public string FormulaProblemText
    {
        get
        {
            if (!IsCalculated || FormulaContext is not { } ctx) return string.Empty;
            return FormulaValidator.Validate(_column.Formula, ctx).Errors.FirstOrDefault() is { } e ? $"{e.Code} {e.Message}" : string.Empty;
        }
    }

    // ---- Stat tick ----

    /// <summary>Whether the column is in the table's stat columns (mean, SD, min, max). Only a reading column can be ticked; no list means every reading column.</summary>
    /// <remarks>
    /// One rule for every tick (A22-14): through the table editor's <see cref="PageTableEditorViewModel.SetStatTick"/> when the
    /// column belongs to one, else <see cref="PageTableEditorViewModel.TryStatTick"/> on the table. Unticking the last ticked column
    /// is refused with a notice and the box stays ticked (S415).
    /// </remarks>
    public bool StatTick
    {
        get => _table is null ? _statTickLocal && IsReading : IsReading && (_table.StatColumns?.Contains(_column.Id, StringComparer.Ordinal) ?? true);
        set
        {
            if (!IsReading) { if (value) Notice = "Only a reading column can be ticked for statistics."; return; }
            if (value == StatTick) return;
            if (_table is null) _statTickLocal = value;
            else if (!PageTableEditorViewModel.TryStatTick(_table, _column.Id, value, out var stats))
            {
                Notice = "At least one reading column keeps its statistics.";   // S415: the last ticked column
                OnPropertyChanged(nameof(StatTick));                              // the box goes back to what is stored
                return;
            }
            else if (SetStatTick is { } set)
            {
                // A read-only table refuses without a notice (nothing can be edited there); the box goes back.
                if (set(_column.Id, value)) Notice = string.Empty;
                else OnPropertyChanged(nameof(StatTick));
                return;   // the table editor raised the change and ran the edit
            }
            else _table.StatColumns = stats;
            Raise(nameof(StatTick));
        }
    }

    /// <summary>The table editor's tick rule (<see cref="PageTableEditorViewModel.SetStatTick"/>), set by the table editor that made this column editor.</summary>
    internal Func<string, bool, bool>? SetStatTick { get; init; }

    /// <summary>The tick changed elsewhere (another column of the table): the box reads it again.</summary>
    internal void RefreshStatTick() => OnPropertyChanged(nameof(StatTick));

    // ---- Choice items ----

    public ObservableCollection<string> Items { get; }

    private static string Norm(string s) => PageClipboard.Normalize(s);

    /// <summary>Adds one item. Refused (false) when empty, over 60 characters, a duplicate (ignoring case and spaces) or the 50th item is taken.</summary>
    public bool AddItem(string text)
    {
        if (!IsChoice) return false;
        var t = (text ?? string.Empty).Trim();
        if (t.Length == 0 || t.Length > MaxItemLength || Items.Count >= MaxItems || Items.Any(i => Norm(i) == Norm(t))) return false;
        Items.Add(t); SyncItems(); return true;
    }

    /// <summary>Removes the item at the index. Allowed after publish too; <see cref="Problems"/> then carries W512. Stored values are never touched.</summary>
    public bool RemoveItem(int index)
    {
        if (!IsChoice || index < 0 || index >= Items.Count) return false;
        Items.RemoveAt(index); SyncItems(); return true;
    }

    /// <summary>Changes the text of one item (W512 after publish). Stored values keep the old text.</summary>
    public bool RenameItem(int index, string text)
    {
        if (!IsChoice || index < 0 || index >= Items.Count) return false;
        var t = (text ?? string.Empty).Trim();
        if (t.Length == 0 || t.Length > MaxItemLength || Items.Where((_, i) => i != index).Any(i => Norm(i) == Norm(t))) return false;
        Items[index] = t; SyncItems(); return true;
    }

    public bool MoveItem(int from, int to)
    {
        if (!IsChoice || from < 0 || to < 0 || from >= Items.Count || to >= Items.Count) return false;
        if (from == to) return true;
        Items.Move(from, to); SyncItems(); return true;
    }

    /// <summary>Adds a list pasted from Excel: every non-empty cell, in order, becomes an item. Returns how many were added; duplicates, over-long entries and entries past 50 are skipped.</summary>
    public int PasteItems(string clipboard, CultureInfo? culture = null)
    {
        if (!IsChoice || string.IsNullOrEmpty(clipboard)) return 0;
        var block = PageClipboard.Parse(clipboard, culture ?? CultureInfo.CurrentCulture);
        var added = 0;
        foreach (var row in block.Rows)
            foreach (var cell in row)
                if (!string.IsNullOrWhiteSpace(cell) && AddItem(cell)) added++;
        return added;
    }

    private void SyncItems()
    {
        _column.Items = Items.ToList();
        OnPropertyChanged(nameof(Problems)); OnPropertyChanged(nameof(HasProblems));
        Notice = string.Empty; _changed?.Invoke();
    }

    /// <summary>W512 lines: items the last published version has that this column lost.</summary>
    public IReadOnlyList<string> Problems
    {
        get
        {
            if (!IsChoice || _published?.Items is not { } old) return Array.Empty<string>();
            var now = Items.Select(Norm).ToHashSet();
            return old.Where(i => !now.Contains(Norm(i)))
                .Select(i => $"W512 Choice column \"{(string.IsNullOrEmpty(Label) ? _column.Id : Label)}\" lost the item \"{i}\" that the published version has")
                .ToList();
        }
    }
    public bool HasProblems => Problems.Count > 0;

    /// <summary>The validator's messages about this column (from the page editor's problem list), shown beside its fields.</summary>
    public ObservableCollection<string> ValidationProblems { get; } = new();
    public bool HasValidationProblems => ValidationProblems.Count > 0;

    internal void SetValidationProblems(IEnumerable<string> messages)
    {
        ValidationProblems.Clear();
        foreach (var message in messages) ValidationProblems.Add(message);
        OnPropertyChanged(nameof(HasValidationProblems));
    }

    // ---- Defaults ----

    /// <summary>True for a reading, choice or text column of a table with fixed rows.</summary>
    public bool CanHaveDefaults => !IsCalculated && _table is { Rows.Mode: PageRows.Fixed };

    /// <summary>One text per fixed row ("" for none), as stored.</summary>
    public IReadOnlyList<string> Defaults
    {
        get
        {
            var count = RowCount;
            var list = new List<string>(count);
            for (var i = 0; i < count; i++)
                list.Add(_column.Defaults is { } d && i < d.Count && d[i] is { } n ? Text(n) : string.Empty);
            return list;
        }
    }

    private int RowCount => _table?.Rows.Mode == PageRows.Fixed ? _table.Rows.Labels?.Count ?? 0 : 0;

    private static string Text(JsonNode n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n.ToJsonString();

    /// <summary>Sets one row's default. Empty clears it. A bad number or a text that is not a choice item is refused (false).</summary>
    public bool SetDefault(int row, string? text)
    {
        if (!CanHaveDefaults || row < 0 || row >= RowCount) return false;
        JsonNode? node = null;
        if (!string.IsNullOrWhiteSpace(text))
        {
            var t = text.Trim();
            if (IsReading)
            {
                var n = PageClipboard.ParseNumber(t, CultureInfo.CurrentCulture, _column.Unit);
                if (n.Value is not { } value) return false;
                node = JsonValue.Create(value);
            }
            else if (IsChoice)
            {
                var pick = Items.FirstOrDefault(i => Norm(i) == Norm(t));
                if (pick is null) return false;
                node = JsonValue.Create(pick);
            }
            else
            {
                if (t.Length > 1000) return false;
                node = JsonValue.Create(t);
            }
        }
        var list = EnsureDefaults();
        list[row] = node;
        StoreDefaults(list);
        return true;
    }

    /// <summary>Fills the defaults from a pasted column, starting at the first row, with the <see cref="PageClipboard"/> parser. Returns how many rows were filled; entries that do not fit the kind are skipped.</summary>
    public int PasteDefaults(string clipboard, CultureInfo? culture = null)
    {
        if (!CanHaveDefaults || string.IsNullOrEmpty(clipboard) || _table is null) return 0;
        var scratch = new PageTable { Id = _table.Id, Rows = _table.Rows, Columns = new List<PageColumn> { _column } };
        var result = PageClipboard.ApplyTo(PageClipboard.Parse(clipboard, culture ?? CultureInfo.CurrentCulture), scratch, 1, 1);
        var list = EnsureDefaults(); var filled = 0;
        for (var r = 0; r < list.Count; r++)
        {
            if (result.Entries.TableCell(_table.Id, _column.Id, r + 1) is not { Length: > 0 } text) continue;
            if (IsReading) { if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) continue; list[r] = JsonValue.Create(d); }
            else list[r] = JsonValue.Create(text);
            filled++;
        }
        if (filled > 0) StoreDefaults(list);
        return filled;
    }

    private List<JsonNode?> EnsureDefaults()
    {
        var list = new List<JsonNode?>(_column.Defaults ?? new List<JsonNode?>());
        while (list.Count < RowCount) list.Add(null);
        return list;
    }

    private void StoreDefaults(List<JsonNode?> list)
    {
        _column.Defaults = list.All(n => n is null) ? null : list;
        Raise(nameof(Defaults));
    }

    // ---- Layer ----

    /// <summary>In a layer: the base value of each field that this column changed, such as "Unit: mGy; Items: A, B". Empty when nothing differs or there is no base.</summary>
    public string BaseValueText
    {
        get
        {
            if (_base is null) return string.Empty;
            var parts = new List<string>();
            void Cmp(string name, string? now, string? then) { if ((now ?? string.Empty) != (then ?? string.Empty)) parts.Add($"{name}: {(string.IsNullOrEmpty(then) ? "(none)" : then)}"); }
            Cmp("Label", _column.Label, _base.Label);
            Cmp("Unit", _column.Unit, _base.Unit);
            Cmp("Decimals", _column.Decimals?.ToString(CultureInfo.InvariantCulture), _base.Decimals?.ToString(CultureInfo.InvariantCulture));
            Cmp("Formula", _column.Formula, _base.Formula);
            Cmp("Items", string.Join(", ", _column.Items ?? new()), string.Join(", ", _base.Items ?? new()));
            return string.Join("; ", parts);
        }
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private void Raise(string name)
    {
        OnPropertyChanged(name); OnPropertyChanged(nameof(BaseValueText)); Notice = string.Empty; _changed?.Invoke();
    }
}
