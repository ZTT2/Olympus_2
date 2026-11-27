using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.ViewModels;

/// <summary>The meter file header names of one column, as one comma list.</summary>
public sealed record ImportAlias(string ColumnId, string Label, string Names);

/// <summary>The layer origin tag (Base, Changed or Added) of one column.</summary>
public sealed record LayerItemTag(string Id, string Label, string Tag);

/// <summary>
/// The editor of one table of an input page: columns (add, remove, move), fixed row labels, the start and maximum rows of an open table,
/// the <c>statColumns</c> ticks and the meter file mapping. It edits the <see cref="PageTable"/> of its page directly and tells the page editor
/// after each change. No Avalonia type.
/// </summary>
public partial class PageTableEditorViewModel : ViewModelBase
{
    private readonly PageEditorViewModel _owner;

    internal PageTableEditorViewModel(PageTable model, PageEditorViewModel owner)
    {
        Model = model; _owner = owner;
        foreach (var column in model.Columns) Columns.Add(MakeColumn(column));
        foreach (var label in model.Rows.Labels ?? new List<string>()) RowLabels.Add(label);
        RefreshImportAliases();
    }

    /// <summary>The table being edited (the object inside the page).</summary>
    public PageTable Model { get; }
    public string Id => Model.Id;
    public bool IsOpen => Model.Rows.Mode == PageRows.Open;
    public bool IsReadOnly => _owner.IsReadOnly;
    /// <summary>True when a published version has this table, so its id cannot change.</summary>
    public bool IsIdLocked => _owner.IsLocked(Model.Id, null);

    /// <summary>The label shown to people; it can change at any time.</summary>
    public string Label
    {
        get => Model.Label ?? Model.Id;
        set
        {
            if (IsReadOnly || Label == value) return;
            Model.Label = value; OnPropertyChanged(); _owner.Edited();
        }
    }

    public ObservableCollection<PageColumnEditorViewModel> Columns { get; } = new();
    public ObservableCollection<string> RowLabels { get; } = new();

    /// <summary>Rows shown at first in an open table (3 when not set). Ignored on a fixed table.</summary>
    public int Start
    {
        get => Model.Rows.Start ?? 3;
        set
        {
            if (!IsOpen || IsReadOnly) return;
            var next = Math.Clamp(value, 1, Math.Min(20, MaxRows));
            if (next == Start) return;
            Model.Rows.Start = next; OnPropertyChanged(); _owner.Edited();
        }
    }

    /// <summary>Most rows an open table can have (50 when not set). Ignored on a fixed table.</summary>
    public int MaxRows
    {
        get => Model.Rows.MaxRows ?? 50;
        set
        {
            if (!IsOpen || IsReadOnly) return;
            var next = Math.Clamp(value, Math.Max(1, Start), 100);
            if (next == MaxRows) return;
            Model.Rows.MaxRows = next; OnPropertyChanged(); _owner.Edited();
        }
    }

    /// <summary>The name of the row header in an open table; null for none.</summary>
    public string? RowHeader
    {
        get => Model.RowLabel;
        set
        {
            if (!IsOpen || IsReadOnly) return;
            var next = string.IsNullOrWhiteSpace(value) ? null : value;
            if (next == Model.RowLabel) return;
            Model.RowLabel = next; OnPropertyChanged(); _owner.Edited();
        }
    }

    /// <summary>The meter file mapping of the table (header names per column, row header, skip rows, decimal).</summary>
    public PageImport? ImportMapping
    {
        get => Model.Import;
        set
        {
            if (IsReadOnly || ReferenceEquals(Model.Import, value)) return;
            Model.Import = value; ImportChanged(); _owner.Edited();
        }
    }

    // ----- meter file mapping (E§4.3) -----

    /// <summary>The values of <see cref="ImportDecimal"/>.</summary>
    public IReadOnlyList<string> ImportDecimals { get; } = new[] { "auto", "comma", "point" };

    public bool HasImport => Model.Import is not null;

    /// <summary>True when the row header of the mapping applies: only a table with fixed rows has one (S423).</summary>
    public bool CanEditImportRowHeader => !IsOpen;

    /// <summary>One entry per column that a meter file can fill (not calculated): the id and the header names, one text with commas.</summary>
    public ObservableCollection<ImportAlias> ImportAliases { get; } = new();

    /// <summary>Turns the mapping on with its defaults (the first row is the header, decimal auto). False when it is on already.</summary>
    public bool AddImportMapping()
    {
        if (IsReadOnly || Model.Import is not null) return false;
        Model.Import = new PageImport { SkipRows = 0, Decimal = "auto" };
        ImportChanged(); _owner.Edited();
        return true;
    }

    /// <summary>Turns the mapping off and drops it.</summary>
    public bool RemoveImportMapping()
    {
        if (IsReadOnly || Model.Import is null) return false;
        Model.Import = null;
        ImportChanged(); _owner.Edited();
        return true;
    }

    /// <summary>The name of the column in a meter file that holds the row labels (a fixed table only); null for none.</summary>
    public string? ImportRowHeader
    {
        get => Model.Import?.RowHeader;
        set => SetImportRowHeader(value);
    }

    /// <summary>Sets the row header of the mapping. Refused (false) on an open table, with no mapping or when read-only.</summary>
    public bool SetImportRowHeader(string? header)
    {
        if (IsReadOnly || IsOpen || Model.Import is not { } import) return false;
        var next = string.IsNullOrWhiteSpace(header) ? null : header.Trim();
        if (next == import.RowHeader) return false;
        import.RowHeader = next; OnPropertyChanged(nameof(ImportRowHeader)); _owner.Edited();
        return true;
    }

    /// <summary>The rows to skip before the header row of the file (0 to 20).</summary>
    public int ImportSkipRows
    {
        get => Model.Import?.SkipRows ?? 0;
        set => SetImportSkipRows(value);
    }

    /// <summary>Sets the skip rows, kept between 0 and 20. False when nothing changed.</summary>
    public bool SetImportSkipRows(int rows)
    {
        if (IsReadOnly || Model.Import is not { } import) return false;
        var next = Math.Clamp(rows, 0, 20);
        if (next == (import.SkipRows ?? 0)) { OnPropertyChanged(nameof(ImportSkipRows)); return false; }
        import.SkipRows = next; OnPropertyChanged(nameof(ImportSkipRows)); _owner.Edited();
        return true;
    }

    /// <summary>The decimal mark of the file: auto, comma or point.</summary>
    public string ImportDecimal
    {
        get => Model.Import?.Decimal ?? "auto";
        set => SetImportDecimal(value);
    }

    /// <summary>Sets the decimal mark. Refused (false) for any value except auto, comma and point.</summary>
    public bool SetImportDecimal(string? decimalMark)
    {
        if (IsReadOnly || Model.Import is not { } import || decimalMark is null || !ImportDecimals.Contains(decimalMark)) return false;
        if (decimalMark == ImportDecimal) return false;
        import.Decimal = decimalMark; OnPropertyChanged(nameof(ImportDecimal)); _owner.Edited();
        return true;
    }

    /// <summary>
    /// Sets the file header names of one column, as a comma list ("Dose, Air kerma"). A blank list removes the column from the mapping.
    /// Refused (false) for a calculated column, an unknown column or with no mapping.
    /// </summary>
    public bool SetImportAliases(string columnId, string? names)
    {
        if (IsReadOnly || Model.Import is not { } import || Find(columnId) is not { } column || column.Kind == PageColumn.Calculated) return false;
        var list = (names ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        if (list.Count == 0)
        {
            if (import.Columns is not { } map || !map.Remove(columnId)) return false;
            if (map.Count == 0) import.Columns = null;
        }
        else
        {
            import.Columns ??= new Dictionary<string, List<string>>();
            if (import.Columns.TryGetValue(columnId, out var old) && old.SequenceEqual(list)) return false;
            import.Columns[columnId] = list;
        }
        RefreshImportAliases(); _owner.Edited();
        return true;
    }

    private void ImportChanged()
    {
        OnPropertyChanged(nameof(ImportMapping)); OnPropertyChanged(nameof(HasImport));
        OnPropertyChanged(nameof(ImportRowHeader)); OnPropertyChanged(nameof(ImportSkipRows)); OnPropertyChanged(nameof(ImportDecimal));
        RefreshImportAliases();
    }

    private void RefreshImportAliases()
    {
        ImportAliases.Clear();
        if (Model.Import is not { } import) return;
        foreach (var column in Model.Columns.Where(c => c.Kind != PageColumn.Calculated))
            ImportAliases.Add(new ImportAlias(column.Id, column.Label ?? column.Id,
                import.Columns is { } map && map.TryGetValue(column.Id, out var names) ? string.Join(", ", names) : string.Empty));
    }

    // ----- layer origin tags -----

    private string _originTag = string.Empty;

    /// <summary>Base, Changed or Added when the page is a layer; empty otherwise.</summary>
    public string OriginTag { get => _originTag; private set { if (SetProperty(ref _originTag, value)) OnPropertyChanged(nameof(IsLayer)); } }

    /// <summary>True when the page is a layer, so the tags and "Revert To Base" show.</summary>
    public bool IsLayer => _originTag.Length > 0;

    /// <summary>The origin tag of each column in a layer (empty outside one).</summary>
    public ObservableCollection<LayerItemTag> LayerColumns { get; } = new();

    internal void RefreshTags()
    {
        OriginTag = _owner.OriginTag(Model.Id, null);
        var next = _owner.IsLayer ? Model.Columns.Select(c => new LayerItemTag(c.Id, c.Label ?? c.Id, _owner.OriginTag(Model.Id, c.Id))).ToList() : new List<LayerItemTag>();
        if (next.SequenceEqual(LayerColumns)) return;
        LayerColumns.Clear();
        foreach (var item in next) LayerColumns.Add(item);
    }

    /// <summary>The ids of the columns that statistics are computed for; null means every reading column.</summary>
    public IReadOnlyList<string>? StatColumns => Model.StatColumns;

    /// <summary>True when the column kind takes a formula (calculated columns only).</summary>
    public static bool OffersFormula(string kind) => kind == PageColumn.Calculated;

    /// <summary>True when the column exists and takes a formula.</summary>
    public bool ColumnOffersFormula(string columnId) => Find(columnId) is { } column && OffersFormula(column.Kind);

    /// <summary>Writes the formula of a calculated column. Refused (false) for any other kind.</summary>
    public bool SetFormula(string columnId, string? formula)
    {
        if (IsReadOnly || Find(columnId) is not { } column || !OffersFormula(column.Kind)) return false;
        column.Formula = formula ?? string.Empty;
        _owner.Edited();
        Columns[Model.Columns.IndexOf(column)].RefreshFormula();
        return true;
    }

    /// <summary>Adds a column of the given kind (set at creation only) at the end and returns its editor.</summary>
    public PageColumnEditorViewModel? AddColumn(string kind = PageColumn.Reading)
    {
        if (IsReadOnly || kind is not (PageColumn.Reading or PageColumn.Calculated or PageColumn.Choice or PageColumn.Text)) return null;
        var column = new PageColumn { Id = TestPageCopier.Unique("column", Model.Columns.Select(c => c.Id)), Kind = kind };
        column.Label = "Column " + (Model.Columns.Count + 1);
        if (kind == PageColumn.Calculated) column.Formula = string.Empty;
        if (kind == PageColumn.Choice) column.Items = new List<string> { "Yes", "No" };
        Model.Columns.Add(column);
        var editor = MakeColumn(column);
        Columns.Add(editor);
        _owner.Edited();
        return editor;
    }

    /// <summary>Removes a column and its mentions in <c>statColumns</c> and the meter file mapping.</summary>
    public bool RemoveColumn(string columnId)
    {
        if (IsReadOnly || Find(columnId) is not { } column) return false;
        var index = Model.Columns.IndexOf(column);
        Model.Columns.RemoveAt(index); Columns.RemoveAt(index);
        if (Model.StatColumns is { } stats)
        {
            stats.RemoveAll(id => string.Equals(id, columnId, StringComparison.Ordinal));
            if (stats.Count == 0) Model.StatColumns = null;
        }
        Model.Import?.Columns?.Remove(columnId);
        _owner.Edited();
        return true;
    }

    /// <summary>Moves a column to the position <paramref name="index"/> (0-based, in the list after the move). False when nothing moved.</summary>
    public bool MoveColumn(string tableId, string columnId, int index)
    {
        if (IsReadOnly || tableId != Model.Id || Find(columnId) is not { } column) return false;
        var from = Model.Columns.IndexOf(column);
        var to = Math.Clamp(index, 0, Model.Columns.Count - 1);
        if (from == to) return false;
        Model.Columns.RemoveAt(from); Model.Columns.Insert(to, column);
        Columns.Move(from, to);
        _owner.Edited();
        return true;
    }

    /// <summary>Ticks or unticks a reading column for statistics. Only reading columns can be ticked (false otherwise).
    /// The page editor's checkbox (<see cref="PageColumnEditorViewModel.StatTick"/>) comes here.</summary>
    public bool SetStatTick(string columnId, bool ticked)
    {
        if (IsReadOnly || Find(columnId) is not { Kind: PageColumn.Reading } || !TryStatTick(Model, columnId, ticked, out var stats)) return false;
        Model.StatColumns = stats;
        foreach (var editor in Columns) editor.RefreshStatTick();
        OnPropertyChanged(nameof(StatColumns));
        _owner.Edited();
        return true;
    }

    /// <summary>
    /// The stat columns of <paramref name="table"/> after ticking or unticking a reading column, in column order; null means every
    /// reading column. False when it would untick the last one: at least one column stays ticked (S415).
    /// </summary>
    internal static bool TryStatTick(PageTable table, string columnId, bool ticked, out List<string>? stats)
    {
        var reading = table.Columns.Where(c => c.Kind == PageColumn.Reading).Select(c => c.Id).ToList();
        var list = (table.StatColumns ?? reading).ToList();
        if (ticked && !list.Contains(columnId)) list.Add(columnId);
        if (!ticked) list.Remove(columnId);
        stats = null;
        if (list.Count == 0) return false;
        list = reading.Where(list.Contains).ToList();
        stats = list.Count == reading.Count ? null : list;
        return true;
    }

    /// <summary>Adds a fixed row label at the end. Each column that has defaults gets an empty entry for the new row.</summary>
    public bool AddRowLabel(string label)
    {
        if (IsReadOnly || IsOpen || string.IsNullOrWhiteSpace(label)) return false;
        Model.Rows.Labels ??= new List<string>();
        Model.Rows.Labels.Add(label); RowLabels.Add(label);
        foreach (var column in Model.Columns) column.Defaults?.Add(null);
        _owner.Edited();
        return true;
    }

    /// <summary>Removes the fixed row label at <paramref name="index"/> and the matching default and demo entry of each column. The last label stays.</summary>
    public bool RemoveRowLabel(int index)
    {
        if (IsReadOnly || IsOpen || Model.Rows.Labels is not { } labels || labels.Count <= 1 || index < 0 || index >= labels.Count) return false;
        labels.RemoveAt(index); RowLabels.RemoveAt(index);
        foreach (var column in Model.Columns)
        {
            if (column.Defaults is { } defaults && index < defaults.Count) defaults.RemoveAt(index);
            if (column.Demo is { } demo && index < demo.Count) demo.RemoveAt(index);
        }
        _owner.Edited();
        return true;
    }

    /// <summary>Changes the text of a fixed row label (allowed at any time; rows are stored by position).</summary>
    public bool SetRowLabel(int index, string label)
    {
        if (IsReadOnly || IsOpen || Model.Rows.Labels is not { } labels || index < 0 || index >= labels.Count || string.IsNullOrWhiteSpace(label)) return false;
        if (labels[index] == label) return false;
        labels[index] = label; RowLabels[index] = label;
        _owner.Edited();
        return true;
    }

    /// <summary>Moves a fixed row label (and the default and demo entries of every column with it) to <paramref name="to"/>.</summary>
    public bool MoveRowLabel(int from, int to)
    {
        if (IsReadOnly || IsOpen || Model.Rows.Labels is not { } labels || from < 0 || from >= labels.Count) return false;
        to = Math.Clamp(to, 0, labels.Count - 1);
        if (from == to) return false;
        void Move(List<JsonNode?>? list)
        {
            if (list is null || from >= list.Count) return;
            var item = list[from]; list.RemoveAt(from); list.Insert(Math.Min(to, list.Count), item);
        }
        var label = labels[from]; labels.RemoveAt(from); labels.Insert(to, label); RowLabels.Move(from, to);
        foreach (var column in Model.Columns) { Move(column.Defaults); Move(column.Demo); }
        _owner.Edited();
        return true;
    }

    /// <summary>Updates the mirror of a column after an id or label rename done by the page editor.</summary>
    internal void Refresh()
    {
        for (var i = 0; i < Columns.Count && i < Model.Columns.Count; i++)
        {
            Columns[i].Label = Model.Columns[i].Label ?? Model.Columns[i].Id;
            Columns[i].StatTick = Model.Columns[i].Kind == PageColumn.Reading && IsTicked(Model.Columns[i].Id);
        }
        OnPropertyChanged(nameof(Id)); OnPropertyChanged(nameof(Label)); OnPropertyChanged(nameof(StatColumns)); OnPropertyChanged(nameof(IsReadOnly));
        RefreshImportAliases();
    }

    // ----- card: collapse state, kind, problems, the Add and "⋯" menu commands (view state only; nothing is stored) -----

    /// <summary>True when the table's card shows its editor; kept by the page editor (by table id) while the screen is open.</summary>
    public bool IsExpanded
    {
        get => _owner.IsCardExpanded(PageEditorViewModel.TableCardKey(Model.Id), Model == _owner.Page.Tables.FirstOrDefault());
        set
        {
            if (IsExpanded == value) return;
            _owner.SetCardExpanded(PageEditorViewModel.TableCardKey(Model.Id), value);
            OnPropertyChanged();
        }
    }

    /// <summary>Opens or closes the card.</summary>
    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;

    /// <summary>"Fixed table" or "Open table", the kind chip of the card header.</summary>
    public string KindText => IsOpen ? "Open table" : "Fixed table";

    /// <summary>The table's own problems (not those of one column), as plain messages, shown at the top of the card.</summary>
    public ObservableCollection<string> CardProblems { get; } = new();

    /// <summary>Every problem of the table and its columns: the count chip of the card header.</summary>
    public int ProblemCount { get; private set; }
    public bool HasProblems => ProblemCount > 0;
    public string ProblemCountText => ProblemCount == 1 ? "1 problem" : $"{ProblemCount} problems";

    /// <summary>Fills <see cref="CardProblems"/>, the count and each column's own problems from the page editor's problem list.</summary>
    internal void SetProblems(IReadOnlyList<SuiteProblem> problems)
    {
        var mine = problems.Where(p => PageEditorViewModel.MentionsTable(p.Message, Model.Id)).ToList();
        var byColumn = new HashSet<SuiteProblem>();
        foreach (var column in Columns)
        {
            var own = mine.Where(p => PageEditorViewModel.MentionsColumn(p.Message, Model.Id, column.Id)).ToList();
            foreach (var p in own) byColumn.Add(p);
            column.SetValidationProblems(own.Select(p => p.Message));
        }
        CardProblems.Clear();
        foreach (var p in mine.Where(p => !byColumn.Contains(p))) CardProblems.Add(p.Message);
        ProblemCount = mine.Count;
        OnPropertyChanged(nameof(ProblemCount)); OnPropertyChanged(nameof(HasProblems)); OnPropertyChanged(nameof(ProblemCountText));
    }

    /// <summary>Add menu: adds a column of the kind ("reading", "calculated", "choice" or "text") and opens the card.</summary>
    [RelayCommand]
    private void AddColumnOfKind(string? kind)
    {
        if (AddColumn(kind ?? PageColumn.Reading) is not null) IsExpanded = true;
    }

    /// <summary>Add menu: adds the meter file mapping (shown only while the table has none).</summary>
    [RelayCommand]
    private void AddMeterFileMapping()
    {
        if (AddImportMapping()) IsExpanded = true;
    }

    /// <summary>"⋯" menu: removes the meter file mapping (shown only while the table has one).</summary>
    [RelayCommand]
    private void RemoveMeterFileMapping() => RemoveImportMapping();

    /// <summary>"⋯" menu, in a layer: Revert To Base for the whole table.</summary>
    [RelayCommand]
    private void RevertTableToBase() => _owner.RevertToBase(Model.Id, null);

    /// <summary>"⋯" menu, in a layer: Revert To Base for one column (one item per column, as the old per-column buttons).</summary>
    [RelayCommand]
    private void RevertColumnToBase(LayerItemTag? column)
    {
        if (column is not null) _owner.RevertToBase(Model.Id, column.Id);
    }

    /// <summary>"⋯" menu: removes the table (the whole-draft Undo brings it back).</summary>
    [RelayCommand]
    private void RemoveTable() => _owner.RemoveTable(Model.Id);

    private PageColumn? Find(string columnId) => Model.Columns.FirstOrDefault(c => c.Id == columnId);
    private bool IsTicked(string columnId) => Model.StatColumns is null || Model.StatColumns.Contains(columnId);

    // The column editor writes straight into the model column; a locked id (a published version has it) is given as its published column.
    private PageColumnEditorViewModel MakeColumn(PageColumn column) =>
        new(column, Model, _owner.Page, () => _owner.FormulaContextFor(FormulaPart.PageColumn, Model.Id),
            publishedColumn: _owner.IsLocked(Model.Id, column.Id) ? column : null, changed: _owner.Edited) { SetStatTick = SetStatTick };
}
