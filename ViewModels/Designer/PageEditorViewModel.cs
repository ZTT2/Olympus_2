using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.ViewModels;

/// <summary>A base table (<paramref name="TableId"/>) or page cell (<paramref name="CellId"/>) that a layer page has removed.</summary>
public sealed record RemovedItem(string? TableId, string? CellId, string Label);

/// <summary>What a <see cref="PageEditorViewModel"/> knows about the suite around its page.</summary>
public sealed class PageEditorContext
{
    /// <summary>The draft definition the page belongs to: for the Problems strip, "Used by" and the formula rewrite of a rename. May be null.</summary>
    public SuiteDefinition? Definition { get; init; }

    /// <summary>The published versions of the suite (oldest first). An id that any of them has is locked.</summary>
    public IReadOnlyCollection<SuiteDefinition>? Published { get; init; }

    /// <summary>The suite's modality, for the unit attribute keys formulas may use.</summary>
    public string? Modality { get; init; }

    /// <summary>The timer that delays the Problems strip and the preview by 300 ms after the last change; null refreshes at once.</summary>
    public IDraftTimer? ProblemsTimer { get; init; }

    /// <summary>
    /// The draft's own problems (<see cref="SuiteDraftViewModel.CurrentProblems"/>): a page of <see cref="Definition"/> filters them instead of
    /// validating the suite again (D129). A layer's page, checked in a working definition of its own, still validates itself. Null: validate.
    /// </summary>
    public Func<IReadOnlyList<SuiteProblem>>? DraftProblems { get; init; }
}

/// <summary>
/// The page editor (E§4.3): add, remove and rename tables and page cells, the Problems strip (300 ms after the last change), "Used by"
/// and the live preview. The same view model serves the base and a layer: the owner passes the page to edit and an <c>changed</c> callback
/// that writes it. It edits the page object it is given. No Avalonia type.
/// </summary>
public partial class PageEditorViewModel : ViewModelBase, IDisposable
{
    private static readonly TimeSpan ProblemsDelay = TimeSpan.FromMilliseconds(300);
    private readonly Action? _changed;
    private readonly PageEditorContext? _context;
    private bool _disposed;
    private bool _isReadOnly;
    private InputPageViewModel? _preview;
    private IReadOnlyList<string> _usedBy = Array.Empty<string>();

    /// <param name="basePage">In a layer: the page of the layer below (from <see cref="IPageScope.BasePage"/>), which the origin tags compare with and "Revert To Base" restores from.</param>
    /// <param name="isLayer">True when the page is edited as a layer; the origin tags and "Revert To Base" show only then.</param>
    public PageEditorViewModel(SuitePage page, Action? changed = null, PageEditorContext? context = null, bool isReadOnly = false,
        SuitePage? basePage = null, bool isLayer = false)
    {
        Page = page; _changed = changed; _context = context; _isReadOnly = isReadOnly; _basePage = basePage; _isLayer = isLayer;
        foreach (var table in page.Tables) Tables.Add(new PageTableEditorViewModel(table, this));
        foreach (var cell in page.Cells) Cells.Add(PageCellEditorViewModel.From(cell, this));
        if (context?.ProblemsTimer is { } timer) timer.Tick += OnTick;
        RefreshAll();
        RefreshTags();
    }

    public SuitePage Page { get; }

    // ----- layer mode -----

    private SuitePage? _basePage;
    private bool _isLayer;
    private static readonly JsonSerializerOptions TagJson = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>True when the page is edited as a layer over <see cref="BasePage"/>.</summary>
    public bool IsLayer
    {
        get => _isLayer;
        set { if (SetProperty(ref _isLayer, value)) RefreshTags(); }
    }

    /// <summary>The page of the layer below, or null (then every item of a layer page counts as added).</summary>
    public SuitePage? BasePage
    {
        get => _basePage;
        set { if (SetProperty(ref _basePage, value)) RefreshTags(); }
    }

    public const string TagBase = "Base";
    public const string TagChanged = "Changed";
    public const string TagAdded = "Added";

    /// <summary>Base, Changed or Added for the page of a layer; empty outside a layer.</summary>
    public string PageOriginTag => OriginTag(null, null);

    /// <summary>Base items that the layer page no longer has (tables and page cells), each one can be restored.</summary>
    public ObservableCollection<RemovedItem> RemovedItems { get; } = new();
    public bool HasRemovedItems => RemovedItems.Count > 0;

    /// <summary>
    /// The origin tag of one item: the page (both ids null), a table (<paramref name="tableId"/> only), a page cell (<paramref name="itemId"/> only)
    /// or a column (both). Base when it equals the base item, Changed when it differs, Added when the base has no such item. Empty outside a layer.
    /// </summary>
    public string OriginTag(string? tableId, string? itemId)
    {
        if (!IsLayer) return string.Empty;
        if (tableId is null && itemId is null) return BasePage is null ? TagAdded : Same(Page, BasePage) ? TagBase : TagChanged;
        if (BasePage is null) return TagAdded;
        if (tableId is null)
        {
            var cell = Page.Cells.FirstOrDefault(c => c.Id == itemId); var baseCell = BasePage.Cells.FirstOrDefault(c => c.Id == itemId);
            return baseCell is null ? TagAdded : Same(cell, baseCell) ? TagBase : TagChanged;
        }
        var table = Page.Tables.FirstOrDefault(t => t.Id == tableId); var baseTable = BasePage.Tables.FirstOrDefault(t => t.Id == tableId);
        if (baseTable is null) return TagAdded;
        if (itemId is null) return Same(table, baseTable) ? TagBase : TagChanged;
        var column = table?.Columns.FirstOrDefault(c => c.Id == itemId); var baseColumn = baseTable.Columns.FirstOrDefault(c => c.Id == itemId);
        return baseColumn is null ? TagAdded : Same(column, baseColumn) ? TagBase : TagChanged;
    }

    private static bool Same<T>(T? a, T? b) => JsonSerializer.Serialize(a, TagJson) == JsonSerializer.Serialize(b, TagJson);

    /// <summary>
    /// Restores one item from the base page with <see cref="PageRevert.Drop"/>: the page (both ids null), a table, a page cell or a column.
    /// The edited page object keeps its identity; the editors are rebuilt. False when there is no layer, no base page or the page is read-only.
    /// </summary>
    public bool RevertToBase(string? tableId, string? itemId)
    {
        if (IsReadOnly || !IsLayer || BasePage is not { } basePage) return false;
        var result = PageRevert.Drop(Page, basePage, new PageItemPath(Page.Id, tableId, itemId));
        Page.Name = result.Name; Page.Test = result.Test;
        Page.Tables.Clear(); Page.Tables.AddRange(result.Tables);
        Page.Cells.Clear(); Page.Cells.AddRange(result.Cells);
        Tables.Clear(); Cells.Clear();
        foreach (var table in Page.Tables) Tables.Add(new PageTableEditorViewModel(table, this));
        foreach (var cell in Page.Cells) Cells.Add(PageCellEditorViewModel.From(cell, this));
        DistributeProblems();
        Edited();
        return true;
    }

    /// <summary>Recomputes every origin tag and the removed-item list. Runs after each edit.</summary>
    internal void RefreshTags()
    {
        OnPropertyChanged(nameof(PageOriginTag));
        RemovedItems.Clear();
        if (IsLayer && BasePage is { } basePage)
        {
            foreach (var table in basePage.Tables.Where(t => Page.Tables.All(p => p.Id != t.Id))) RemovedItems.Add(new RemovedItem(table.Id, null, table.Label ?? table.Id));
            foreach (var cell in basePage.Cells.Where(c => Page.Cells.All(p => p.Id != c.Id))) RemovedItems.Add(new RemovedItem(null, cell.Id, cell.Label ?? cell.Id));
        }
        OnPropertyChanged(nameof(HasRemovedItems));
        foreach (var table in Tables) table.RefreshTags();
        foreach (var cell in Cells) cell.OriginTag = OriginTag(null, cell.Id);
    }

    public ObservableCollection<PageTableEditorViewModel> Tables { get; } = new();
    public ObservableCollection<PageCellEditorViewModel> Cells { get; } = new();

    /// <summary>The problems of the page, errors first: F218 to F227, S414 to S424 and W509 to W512 (never S425). Refreshed 300 ms after the last change.</summary>
    public ObservableCollection<SuiteProblem> Problems { get; } = new();
    public bool HasProblems => Problems.Count > 0;

    /// <summary>The real entry view of the page, fed by the demo values, else the defaults, else the generated series.</summary>
    public InputPageViewModel? Preview { get => _preview; private set => SetProperty(ref _preview, value); }

    public bool IsReadOnly
    {
        get => _isReadOnly;
        set
        {
            if (!SetProperty(ref _isReadOnly, value)) return;
            foreach (var table in Tables) table.Refresh();
            foreach (var cell in Cells) cell.Refresh();
        }
    }

    /// <summary>The ids of the tests that read the page, in suite order. Derived and read-only.</summary>
    public IReadOnlyList<string> UsedBy { get => _usedBy; private set => SetProperty(ref _usedBy, value); }

    // ----- structure -----

    /// <summary>Adds a table with one reading column (a fixed table with one row, or an open one) and returns its editor.</summary>
    public PageTableEditorViewModel? AddTable(bool open = false)
    {
        if (IsReadOnly) return null;
        var table = new PageTable
        {
            Id = TestPageCopier.Unique("table", AllItemIds()),
            Rows = open ? new PageRows { Mode = PageRows.Open, Start = 3, MaxRows = 50 } : new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "Row 1" } },
            Columns = { new PageColumn { Id = "value", Label = "Value", Kind = PageColumn.Reading } }
        };
        table.Label = "Table " + (Page.Tables.Count + 1);
        SetCardExpanded(TableCardKey(table.Id), true);
        Page.Tables.Add(table);
        var editor = new PageTableEditorViewModel(table, this);
        Tables.Add(editor);
        Edited();
        return editor;
    }

    public bool RemoveTable(string tableId)
    {
        var index = Page.Tables.FindIndex(t => t.Id == tableId);
        if (IsReadOnly || index < 0) return false;
        Page.Tables.RemoveAt(index); Tables.RemoveAt(index);
        Edited();
        return true;
    }

    /// <summary>Adds a reading or calculated page cell and returns its editor.</summary>
    public PageCellEditorViewModel? AddCell(string kind = PageColumn.Reading)
    {
        if (IsReadOnly || kind is not (PageColumn.Reading or PageColumn.Calculated)) return null;
        var cell = new PageCell { Id = TestPageCopier.Unique("cell", AllItemIds()), Kind = kind };
        cell.Label = "Cell " + (Page.Cells.Count + 1);
        SetCardExpanded(CellCardKey(cell.Id), true);
        if (kind == PageColumn.Calculated) cell.Formula = string.Empty;
        Page.Cells.Add(cell);
        var editor = PageCellEditorViewModel.From(cell, this);
        Cells.Add(editor);
        Edited();
        return editor;
    }

    public bool RemoveCell(string cellId)
    {
        var index = Page.Cells.FindIndex(c => c.Id == cellId);
        if (IsReadOnly || index < 0) return false;
        Page.Cells.RemoveAt(index); Cells.RemoveAt(index);
        Edited();
        return true;
    }

    // ----- rename -----

    /// <summary>
    /// Changes the label of one item. The item is the page (both ids null: its name), a table (<paramref name="tableId"/> only), a page cell
    /// (<paramref name="itemId"/> only) or a column (both). Ids are fixed once created, so nothing here changes one. Returns null when done,
    /// else the reason.
    /// </summary>
    public string? Rename(string? tableId, string? itemId, string newLabel)
    {
        if (IsReadOnly) return "This page is read-only.";
        PageTable? table = null; PageColumn? column = null; PageCell? cell = null;
        if (tableId is not null)
        {
            table = Page.Tables.FirstOrDefault(t => t.Id == tableId);
            if (table is null) return $"There is no table '{tableId}'.";
            if (itemId is not null && (column = table.Columns.FirstOrDefault(c => c.Id == itemId)) is null) return $"There is no column '{itemId}'.";
        }
        else if (itemId is not null && (cell = Page.Cells.FirstOrDefault(c => c.Id == itemId)) is null) return $"There is no page cell '{itemId}'.";

        if (column is not null) column.Label = newLabel;
        else if (table is not null) table.Label = newLabel;
        else if (cell is not null) cell.Label = newLabel;
        else Page.Name = newLabel;
        SyncMirrors();
        Edited();
        return null;
    }

    // ----- change tracking, Problems, preview -----

    /// <summary>The same column in the last published version (what the W512 line compares with), or null when that version has no such column.</summary>
    internal PageColumn? PublishedColumn(string tableId, string columnId) =>
        _context?.Published?.LastOrDefault()?.Pages.FirstOrDefault(p => p.Id == Page.Id)
            ?.Tables.FirstOrDefault(t => t.Id == tableId)?.Columns.FirstOrDefault(c => c.Id == columnId);

    internal bool IsLocked(string? tableId, string? itemId)
    {
        if (_context?.Published is not { } published) return false;
        foreach (var version in published)
            foreach (var page in version.Pages.Where(p => p.Id == Page.Id))
            {
                if (tableId is null && itemId is null) return true;
                if (tableId is null) { if (page.Cells.Any(c => c.Id == itemId)) return true; continue; }
                var table = page.Tables.FirstOrDefault(t => t.Id == tableId);
                if (table is null) continue;
                if (itemId is null || table.Columns.Any(c => c.Id == itemId)) return true;
            }
        return false;
    }

    // An edit: written at once (the owner's callback), checked after the pause. "Used by", the Problems strip and the preview wait for the
    // Problems timer (300 ms after the last edit), or refresh at once without one (D129).
    internal void Edited()
    {
        RefreshFormulaContexts();
        _changed?.Invoke();
        OnPropertyChanged(string.Empty);
        RefreshTags();
        if (_context?.ProblemsTimer is { } timer) timer.Start(ProblemsDelay);
        else RefreshAll();
    }

    /// <summary>Validates the draft again and lists the problems that concern this page, errors first.</summary>
    public void RefreshProblems()
    {
        var definition = WorkingDefinition();
        var last = _context?.Published?.LastOrDefault();
        var all = _context?.DraftProblems is { } draft && ReferenceEquals(definition, _context.Definition)
            ? draft().ToList()
            : SuiteValidator.Validate(definition, null, null, _context?.Modality, last, null);
        Problems.Clear();
        foreach (var problem in all.Where(Concerns).OrderBy(p => p.Severity == ProblemSeverity.Error ? 0 : p.Severity == ProblemSeverity.Warning ? 1 : 2))
            Problems.Add(problem);
        OnPropertyChanged(nameof(HasProblems));
        DistributeProblems();
    }

    // ----- cards: collapse state and problems beside the item -----

    // The open or closed state of each table and page cell card, by key, while this editor lives (view state only; never stored).
    private readonly Dictionary<string, bool> _expanded = new(StringComparer.Ordinal);

    internal static string TableCardKey(string tableId) => "table:" + tableId;
    internal static string CellCardKey(string cellId) => "cell:" + cellId;

    /// <summary>The open state of a card; <paramref name="fallback"/> until the card was opened or closed (the first card starts open).</summary>
    internal bool IsCardExpanded(string key, bool fallback) => _expanded.TryGetValue(key, out var open) ? open : fallback;

    internal void SetCardExpanded(string key, bool open) => _expanded[key] = open;

    /// <summary>
    /// The page's problems that no table, column or page cell card shows (the validator names those as "table 'id'", "column 'id'"
    /// and "page cell 'id'"); the strip at the top lists these. The cards list the rest beside the item.
    /// </summary>
    public ObservableCollection<SuiteProblem> PageProblems { get; } = new();
    public bool HasPageProblems => PageProblems.Count > 0;

    /// <summary>True when <paramref name="message"/> names the table (the validator's "table 'id'").</summary>
    internal static bool MentionsTable(string message, string tableId) =>
        message.Contains("table '" + tableId + "'", StringComparison.Ordinal);

    /// <summary>True when <paramref name="message"/> names the column of the table ("table 't', column 'c'").</summary>
    internal static bool MentionsColumn(string message, string tableId, string columnId) =>
        message.Contains("table '" + tableId + "', column '" + columnId + "'", StringComparison.Ordinal);

    /// <summary>True when <paramref name="message"/> names the page cell (the validator's "page cell 'id'").</summary>
    internal static bool MentionsCell(string message, string cellId) =>
        message.Contains("page cell '" + cellId + "'", StringComparison.Ordinal);

    private void DistributeProblems()
    {
        var list = Problems.ToList();
        foreach (var table in Tables) table.SetProblems(list);
        foreach (var cell in Cells) cell.SetProblems(list.Where(p => MentionsCell(p.Message, cell.Id)).Select(p => p.Message));
        PageProblems.Clear();
        foreach (var problem in list.Where(p => !Tables.Any(t => MentionsTable(p.Message, t.Id)) && !Cells.Any(c => MentionsCell(p.Message, c.Id))))
            PageProblems.Add(problem);
        OnPropertyChanged(nameof(HasPageProblems));
    }

    /// <summary>Builds the preview from the demo values, else the defaults, else the generated series, and calculates it through <see cref="PageEvaluator"/>.</summary>
    public void RefreshPreview()
    {
        try
        {
            var view = new InputPageViewModel(Page, PageDemoData.Fill(Page), true);
            var slots = PageSlots.From(Page, view.Entries());
            // The evaluator only calculates items that a test reads, so one probe test per calculated item makes every one show.
            var tests = (_context?.Definition?.Tests ?? new List<SuiteTest>()).Where(t => UsedBy.Contains(t.Id)).ToList();
            foreach (var path in CalculatedPaths())
                tests.Add(new SuiteTest { Id = "preview_" + tests.Count, Name = "Preview", Formula = "{" + path + "}" });
            PageEvaluator.Evaluate(slots, tests, _context?.Definition?.Constants);
            view.Show(slots);
            Preview = view;
        }
        catch (ArgumentException)
        {
            Preview = null;   // an item id the entry keys cannot carry (half-typed id): the Problems strip says so
        }
    }

    private void RefreshAll()
    {
        UsedBy = ComputeUsedBy();
        RefreshProblems();
        RefreshPreview();
    }

    private void OnTick()
    {
        _context?.ProblemsTimer?.Stop();
        if (_disposed) return;
        RefreshAll();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_context?.ProblemsTimer is { } timer) { timer.Stop(); timer.Tick -= OnTick; }
    }

    // ----- helpers -----

    private IEnumerable<string> AllItemIds() => Page.Tables.Select(t => t.Id).Concat(Page.Cells.Select(c => c.Id));

    private IEnumerable<string> CalculatedPaths()
    {
        foreach (var cell in Page.Cells.Where(c => c.Kind == PageColumn.Calculated)) yield return "data." + Page.Id + "." + cell.Id;
        foreach (var table in Page.Tables)
            foreach (var column in table.Columns.Where(c => c.Kind == PageColumn.Calculated)) yield return "data." + Page.Id + "." + table.Id + "." + column.Id;
    }

    private SuiteDefinition WorkingDefinition()
    {
        var definition = _context?.Definition;
        if (definition is null) return new SuiteDefinition { Pages = { Page } };
        if (definition.Pages.Any(p => ReferenceEquals(p, Page))) return definition;
        var pages = definition.Pages.Where(p => p.Id != Page.Id).ToList();
        pages.Add(Page);
        return new SuiteDefinition { Pages = pages, Tests = definition.Tests, Constants = definition.Constants, Overrides = definition.Overrides };
    }

    private IReadOnlyList<string> ComputeUsedBy()
    {
        var definition = WorkingDefinition();
        var readers = PageReadAnalysis.Analyze(definition.Pages, definition.Tests).Readers.GetValueOrDefault(Page.Id);
        return readers is null ? Array.Empty<string>() : definition.Tests.Select(t => t.Id).Where(readers.Contains).ToList();
    }

    private static bool IsPageCode(string code) => SuiteProblem.IsPageCode(code);

    private bool Concerns(SuiteProblem problem)
    {
        if (!IsPageCode(problem.Code)) return false;
        if (problem.Code == "S414") return true;
        if (Page.Test is not null && string.Equals(problem.TestId, Page.Test, StringComparison.Ordinal)) return true;
        return Regex.IsMatch(problem.Message, "(?<![A-Za-z0-9_])" + Regex.Escape(Page.Id) + "(?![A-Za-z0-9_])", RegexOptions.CultureInvariant);
    }

    private void SyncMirrors()
    {
        for (var i = 0; i < Tables.Count && i < Page.Tables.Count; i++) Tables[i].Refresh();
        for (var i = 0; i < Cells.Count && i < Page.Cells.Count; i++)
        {
            Cells[i].Refresh();
        }
    }
}
