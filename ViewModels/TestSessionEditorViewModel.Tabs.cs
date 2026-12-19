using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Reporting.Blocks;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Tests tab's tabs and layout: the Data Entry tab (every input page of the session, each table with the tests that use
/// it), one section tab per section of the suite, and the layout toggle (Tabs, or Side by side: Data Entry on the left and
/// the selected section on the right). Each test card shows the readings its formula uses and the report's charts of it.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The name of the Data Entry tab.</summary>
    public const string DataEntryName = "Data Entry";

    /// <summary>Which page items each suite test reads (null on the protocol path or a suite without pages).</summary>
    private PageReadAnalysis? _readAnalysis;

    /// <summary>True while the stored layout is applied, so applying it does not store it again.</summary>
    private bool _loadingLayout;

    /// <summary>True when the Data Entry tab is the one shown (Tabs layout only; Side by side always shows Data Entry).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDataEntryPane), nameof(ShowSectionPane), nameof(ShowPageConflictHint))]
    private bool _isDataEntrySelected;

    /// <summary>The Side by side layout: Data Entry on the left, the selected section tab on the right. Remembered per account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTabsLayout), nameof(IsSideBySideShown), nameof(ShowDataEntryTab), nameof(ShowTabStrip),
        nameof(ShowDataEntryPane), nameof(ShowSectionPane), nameof(ShowPageConflictHint))]
    private bool _isSideBySide;

    /// <summary>The Tabs layout (the other segment of the layout toggle).</summary>
    public bool IsTabsLayout
    {
        get => !IsSideBySide;
        set => IsSideBySide = !value;
    }

    /// <summary>
    /// The input pages the Data Entry tab lists: those a test of this session reads (or owns). A retest of the failed tests, say,
    /// has only some of the suite's tests, so the pages none of them reads are left out: they are still evaluated
    /// (<see cref="InputPages"/>), but an edit there would be saved under no test.
    /// </summary>
    public ObservableCollection<InputPageViewModel> DataEntryPages { get; } = new();

    /// <summary>True when the Data Entry tab has a page to show.</summary>
    public bool HasDataEntryPages => DataEntryPages.Count > 0;

    /// <summary>The layout toggle is offered only when the session has pages to enter (Side by side needs a Data Entry pane).</summary>
    public bool CanChooseLayout => HasDataEntryPages;

    /// <summary>True when the body is split: Data Entry on the left, the section on the right.</summary>
    public bool IsSideBySideShown => IsSideBySide && HasDataEntryPages;

    /// <summary>The Data Entry tab heads the tab strip in the Tabs layout when the session has pages to enter.</summary>
    public bool ShowDataEntryTab => HasDataEntryPages && !IsSideBySide;

    /// <summary>The tab strip shows when there is more than one tab to choose from.</summary>
    public bool ShowTabStrip => ShowDataEntryTab || HasGroupTabs;

    /// <summary>The Data Entry pane is shown: always in Side by side, else while its tab is selected.</summary>
    public bool ShowDataEntryPane => HasDataEntryPages && (IsSideBySide || IsDataEntrySelected);

    /// <summary>The section pane (the test cards) is shown: always in Side by side, else while a section tab is selected.</summary>
    public bool ShowSectionPane => IsSideBySideShown || !IsDataEntrySelected || !HasDataEntryPages;

    /// <summary>The Data Entry tab's badge: how many tables its pages hold ("5 tables"); a page's cells count as one table.</summary>
    public string DataEntryBadge => DataEntryPages.Sum(p => p.Tables.Count + (p.Cells.Count > 0 ? 1 : 0)).Plural("table");

    /// <summary>
    /// On a section tab, why Complete is unavailable while a page has a conflict (the conflict itself is shown on Data Entry).
    /// </summary>
    public bool ShowPageConflictHint => HasPageConflicts && CanEdit && !ShowDataEntryPane;

    public const string PageConflictHint = "Complete is unavailable until the page conflict is resolved on the Data Entry tab.";

    [RelayCommand]
    private void SelectDataEntry()
    {
        if (!HasDataEntryPages) return;
        if (IsSideBySide) return;   // Data Entry is already on the left
        IsDataEntrySelected = true;
    }

    partial void OnIsDataEntrySelectedChanged(bool value) => RefreshGroupSelection();

    partial void OnIsSideBySideChanged(bool value)
    {
        if (value) IsDataEntrySelected = false;
        IsOutlineOpen = !value;
        RefreshGroupSelection();
        if (!_loadingLayout && !IsReadOnlyPreview) TestingLayoutStore.Save(value);
    }

    /// <summary>A live preview of one test in the designer: its pages are read-only demo data and it has no Data Entry tab of its own.</summary>
    internal bool IsReadOnlyPreview => _previewPagesReadOnly;

    /// <summary>Marks the selected section tab, unless the Data Entry tab is the one shown.</summary>
    private void RefreshGroupSelection()
    {
        var dataEntryShown = IsDataEntrySelected && ShowDataEntryTab;
        foreach (var group in TestGroups) group.IsSelected = !dataEntryShown && ReferenceEquals(group, SelectedGroup);
    }

    /// <summary>Called once the pages exist: the read analysis, the Used by lines, the charts, then the stored layout.</summary>
    private void InitDataEntry()
    {
        if (_suite is null) return;
        _readAnalysis ??= PageReadAnalysis.Analyze(_suite.Pages, _suite.TestList);
        BuildUsedBy();
        InitCharts();
        _loadingLayout = true;
        IsSideBySide = HasDataEntryPages && TestingLayoutStore.LoadSideBySide();
        _loadingLayout = false;
        // A session with pages to enter opens on the Data Entry tab (Side by side shows it anyway); one that is only viewed, or
        // is already complete, opens on the first section, where the results are.
        IsDataEntrySelected = HasDataEntryPages && !IsSideBySide && !IsReadOnly && !KeepsComplete;
        OnPropertyChanged(nameof(CanChooseLayout));
        OnPropertyChanged(nameof(ShowTabStrip));
        OnPropertyChanged(nameof(DataEntryBadge));
        OnPropertyChanged(nameof(ShowPageConflictHint));
    }

    /// <summary>
    /// Where the cursor starts on the Data Entry pane when the dialog opens for entry: the first empty reading of its pages, in
    /// the order they are shown (each page's tables, then its cells). Null when the pane is not shown or nothing is left to enter.
    /// </summary>
    public PageCellViewModel? FirstEmptyPageCell() => !ShowDataEntryPane || IsReadOnly ? null :
        DataEntryPages.Where(p => !p.IsReadOnly)
            .SelectMany(p => p.Tables.SelectMany(t => t.Rows.SelectMany(r => r.Cells)).Concat(p.Cells))
            .FirstOrDefault(c => c.IsReading && c.CanEdit && string.IsNullOrWhiteSpace(c.Text));

    // ------------------------------------------------------------------ Used by

    /// <summary>The page items a test reads (empty for a test that reads no page, or on the protocol path).</summary>
    internal IReadOnlyList<PageItemRead> ItemsReadBy(TestEntryViewModel entry) =>
        entry.SuiteTest is { } test && _readAnalysis?.ItemsByTest.TryGetValue(test.Id, out var items) == true
            ? items : Array.Empty<PageItemRead>();

    /// <summary>True when a test reads a table of a page (or, with a null table, one of the page's cells).</summary>
    private bool Reads(TestEntryViewModel entry, string page, string? table) =>
        ItemsReadBy(entry).Any(i => i.Page == page && i.Table == table);

    /// <summary>Sets each table's (and each page's cells') "Used by" line: the tests whose formulas read it, else the page's own test.</summary>
    private void BuildUsedBy()
    {
        foreach (var page in DataEntryPages)
        {
            var owner = Tests.FirstOrDefault(t => t.Definition.Id == page.Definition.Test);
            List<TestEntryViewModel> Users(string? table)
            {
                var users = Tests.Where(t => Reads(t, page.Definition.Id, table)).ToList();
                if (users.Count == 0 && owner is not null) users.Add(owner);
                return users;
            }

            foreach (var table in page.Tables) table.SetUsedBy(Users(table.Definition.Id).Select(t => t.Name).ToList());
            if (page.Cells.Count > 0) page.SetCellsUsedBy(Users(null).Select(t => t.Name).ToList());
        }
    }

    // ------------------------------------------------------------------ Edit in Data Entry

    /// <summary>Raised to ask the view to scroll the Data Entry pane to a table (a <see cref="PageTableViewModel"/>) or a page's cells (an <see cref="InputPageViewModel"/>).</summary>
    public event Action<object>? DataEntryScrollRequested;

    /// <summary>Shows a table of the Data Entry pane (or a page's cells when <paramref name="table"/> is null), highlighted, and scrolls to it.</summary>
    internal void ShowInDataEntry(InputPageViewModel page, PageTableViewModel? table)
    {
        if (!DataEntryPages.Contains(page)) return;
        if (!IsSideBySide) IsDataEntrySelected = true;
        foreach (var p in DataEntryPages)
        {
            p.IsCellsHighlighted = false;
            foreach (var t in p.Tables) t.IsHighlighted = false;
        }

        if (table is not null) table.IsHighlighted = true;
        else page.IsCellsHighlighted = true;
        DataEntryScrollRequested?.Invoke((object?)table ?? page);
    }

    // ------------------------------------------------------------------ Readings used

    /// <summary>
    /// The readings a test's formula uses, as compact read-only tables with the session's values: one per table it reads (the
    /// columns it reads, or every column for a row reference; rows with a value), and one for the page cells it reads.
    /// </summary>
    internal IReadOnlyList<ReadingsUsedTable> ReadingsUsedFor(TestEntryViewModel entry)
    {
        var result = new List<ReadingsUsedTable>();
        foreach (var group in ItemsReadBy(entry).GroupBy(i => (i.Page, i.Table)))
        {
            if (InputPages.FirstOrDefault(p => p.Definition.Id == group.Key.Page) is not { } page) continue;
            if (group.Key.Table is null)
            {
                var ids = group.Select(i => i.Item).ToHashSet(StringComparer.Ordinal);
                var cells = page.Definition.Cells.Select((c, i) => (Definition: c, View: page.Cells[i])).Where(c => ids.Contains(c.Definition.Id)).ToList();
                if (cells.Count == 0) continue;
                result.Add(new ReadingsUsedTable(page, null, page.Name, string.Empty,
                    cells.Select(c => Header(c.View.Label, c.Definition.Unit)).ToList(),
                    new[] { new ReadingsUsedRow(string.Empty, cells.Select(c => c.View.Text ?? string.Empty).ToList()) }));
                continue;
            }

            if (page.Tables.FirstOrDefault(t => t.Definition.Id == group.Key.Table) is not { } table) continue;
            var whole = group.Any(i => i.WholeTable);
            var columns = table.Definition.Columns.Select((c, i) => (Column: c, Index: i))
                .Where(c => whole || group.Any(i => i.Item == c.Column.Id)).ToList();
            if (columns.Count == 0) continue;
            var rows = new List<ReadingsUsedRow>();
            foreach (var row in table.Rows)
            {
                var values = columns.Select(c => c.Index < row.Cells.Count ? row.Cells[c.Index].Text ?? string.Empty : string.Empty).ToList();
                if (values.Any(v => v.Length > 0)) rows.Add(new ReadingsUsedRow(row.Label, values));
            }

            result.Add(new ReadingsUsedTable(page, table, $"{page.Name} › {table.Label}", table.RowLabel,
                columns.Select(c => Header(c.Column.Label ?? c.Column.Id, c.Column.Unit)).ToList(), rows));
        }

        return result;
    }

    private static string Header(string label, string? unit) => string.IsNullOrWhiteSpace(unit) ? label : $"{label} ({unit})";

    // ------------------------------------------------------------------ charts

    /// <summary>
    /// Where the report layout whose data charts the cards show comes from (tests replace it): the session's stamped template
    /// version, or none when the session has no template version (a trial run).
    /// </summary>
    internal static Func<TestSession, ReportLayout?> ChartLayoutSource { get; set; } = DefaultChartLayout;

    internal static ReportLayout? DefaultChartLayout(TestSession session) =>
        session.TemplateVersionID is { } id ? ReportTemplateManager.LayoutFor(id) : null;

    private readonly List<TestChartViewModel> _charts = new();

    /// <summary>
    /// Finds the report template's data charts and gives each to the test it belongs to: the test its formulas or condition name,
    /// else the test that reads most of the page columns the chart plots, a test named as the chart's title first, else the
    /// first such test in suite order.
    /// </summary>
    private void InitCharts()
    {
        if (_stamp is null || InputPages.Count == 0) return;
        // ReportTemplateManager.LayoutFor logs a template it cannot read and falls back to the Standard layout itself.
        if (ChartLayoutSource(_stamp) is not { } layout) return;

        foreach (var block in ChartBlocks(layout.Header.Concat(layout.Body).Concat(layout.Footer)))
        {
            if (OwnerOfChart(block, out var named) is not { } owner) continue;
            var chart = new TestChartViewModel(block, layout.Styles.Accent, named);
            _charts.Add(chart);
            owner.Charts.Add(chart);
        }
    }

    private static IEnumerable<ReportBlock> ChartBlocks(IEnumerable<ReportBlock> blocks)
    {
        foreach (var block in blocks)
        {
            if (block.Type == "dataChart") yield return block;
            if (block.Children is null) continue;
            foreach (var child in ChartBlocks(block.Children.SelectMany(c => c))) yield return child;
        }
    }

    /// <summary>The formulas of a chart: each series' x and y, each reference line's value.</summary>
    internal static IEnumerable<string> ChartFormulas(ReportBlock block)
    {
        var kind = DataChartBlock.KindOf(block);
        foreach (var line in block.Strings("series"))
            if (ReportDataLines.Series(line, kind) is { } s)
            {
                if (!string.IsNullOrWhiteSpace(s.X)) yield return s.X!;
                yield return s.Y;
            }
        foreach (var line in block.Strings("lines"))
            if (ReportDataLines.Reference(line) is { } r) yield return r.Y;
    }

    /// <summary>The test a chart belongs to, or null when no test of this session reads what it plots.</summary>
    private TestEntryViewModel? OwnerOfChart(ReportBlock block, out HashSet<string> named)
    {
        named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var plotted = new List<DataReference>();
        // A value written as a "a ; b ; c" list is one formula per part.
        foreach (var text in ChartFormulas(block).SelectMany(ReportDataLines.ListParts).Append(block.When))
        {
            if (string.IsNullOrWhiteSpace(text) || FormulaParser.Parse(text).Root is not { } root) continue;
            named.UnionWith(FormulaWalker.TestIds(root));
            plotted.AddRange(FormulaWalker.DataReferences(root));
        }

        var title = (block.Str("title") ?? string.Empty).Trim();
        TestEntryViewModel? best = null;
        var bestScore = 0;
        foreach (var entry in Tests.Where(t => t.SuiteTest is not null))
        {
            var reads = ItemsReadBy(entry);
            var score = named.Contains(entry.SuiteTest!.Id) || named.Contains(ForEachKinds.BaseId(entry.SuiteTest.Id)) ? 1000 : 0;
            // An exact column (or cell) read counts twice a whole-table read, so a test that reads what is plotted wins over one
            // that only reads the table through a row reference.
            foreach (var r in plotted)
                if (reads.Any(i => i.Page == r.Page && i.Table == r.Table && i.Item == r.Item)) score += 2;
                else if (reads.Any(i => i.Page == r.Page && i.Table == r.Table && i.WholeTable)) score++;
            // Among the tests that read what it plots, the one the chart is titled after.
            if (score > 0 && title.Length > 0 && string.Equals(title, entry.Name, StringComparison.OrdinalIgnoreCase)) score += 100;
            if (score > bestScore)
            {
                best = entry;
                bestScore = score;
            }
        }

        return best;
    }

    /// <summary>The scope chart formulas are evaluated in: as the report builds it, from the live page values and results.</summary>
    private FormulaScope LiveChartScope()
    {
        var scope = new FormulaScope { Rules = Rules };
        foreach (var (id, page) in _pageSlots) scope.Pages[id] = page;
        scope.AddConstants(_suite?.Constants, lastWins: Rules == FormulaRuleSet.Original);
        scope.AddUnitValues(_unitAttributes);
        foreach (var entry in Tests)
        {
            if (entry.SuiteTest is not { } test || scope.Tests.ContainsKey(test.Id)) continue;
            var state = entry.Status == TestStatus.NotPerformed ? OutcomeState.NotPerformed
                : entry.Evaluation.Value is not null ? OutcomeState.Value : OutcomeState.Incomplete;
            scope.Tests[test.Id] = new TestOutcome(entry.Name, state, entry.Evaluation.Value);
        }

        foreach (var (id, result) in _suiteResults)
            if (!scope.Tests.ContainsKey(id))
                scope.Tests[id] = new TestOutcome(result.TestName, result.Evaluation.Value is not null ? OutcomeState.Value : OutcomeState.Incomplete,
                    result.Evaluation.Value);
        return scope;
    }

    /// <summary>
    /// Called whenever results were worked out again: the readings shown on the cards and their charts follow the values. With
    /// <paramref name="changedTests"/> (a reading of a test changed, not a page) the page values are the same, so Readings used
    /// stay as they are and only the charts that name one of those tests' results are drawn again; without it (a page changed)
    /// every card's Readings used is compared and replaced only where a value changed, and every chart is drawn again.
    /// </summary>
    private void RefreshCardData(IReadOnlyCollection<string>? changedTests = null)
    {
        if (_readAnalysis is null) return;
        if (changedTests is null)
            foreach (var entry in Tests) entry.RefreshReadingsUsed();
        if (_charts.Count == 0) return;
        FormulaScope? scope = null;
        foreach (var chart in _charts)
            if (changedTests is null || chart.NamesAnyOf(changedTests)) chart.Update(scope ??= LiveChartScope());
    }
}

public partial class TestEntryViewModel
{
    private IReadOnlyList<ReadingsUsedTable>? _readingsUsed;

    /// <summary>The readings this test's formula uses, with their current values (read-only; entered on the Data Entry tab).</summary>
    public IReadOnlyList<ReadingsUsedTable> ReadingsUsed => _readingsUsed ??= _owner.ReadingsUsedFor(this);

    /// <summary>True when the test reads input pages: the card shows Readings used and Edit in Data Entry.</summary>
    public bool HasReadingsUsed => _owner.ItemsReadBy(this).Count > 0;

    /// <summary>Edit in Data Entry is offered in the testing dialog, not in the designer's live preview of one test.</summary>
    public bool ShowEditInDataEntry => HasReadingsUsed && !_owner.IsReadOnlyPreview;

    /// <summary>
    /// The page values changed: Readings used is worked out again and replaced (and the card redrawn) only when one of its values
    /// changed. Not yet shown: nothing to compare, it is worked out when first shown.
    /// </summary>
    internal void RefreshReadingsUsed()
    {
        if (!HasReadingsUsed || _readingsUsed is null) return;
        var fresh = _owner.ReadingsUsedFor(this);
        if (ReadingsUsedTable.SameValues(_readingsUsed, fresh)) return;
        _readingsUsed = fresh;
        OnPropertyChanged(nameof(ReadingsUsed));
    }

    /// <summary>"Edit in Data Entry", or "Show in Data Entry" when the session is only viewed.</summary>
    public string EditInDataEntryText => _owner.IsReadOnly ? "Show in Data Entry" : "Edit in Data Entry";

    /// <summary>
    /// Shows the first table this test reads on the Data Entry tab, highlighted: the first table (or page cells to enter) it reads,
    /// so a test that reads calculated cells (worked out from a table) shows the table its readings go in.
    /// </summary>
    [RelayCommand]
    private void EditInDataEntry()
    {
        var reads = _owner.ItemsReadBy(this);
        var first = reads.FirstOrDefault(i => i.Table is not null || !IsCalculatedCell(i)) ?? reads.FirstOrDefault();
        if (first is null || _owner.DataEntryPages.FirstOrDefault(p => p.Definition.Id == first.Page) is not { } page) return;
        _owner.ShowInDataEntry(page, first.Table is null ? null : page.Tables.FirstOrDefault(t => t.Definition.Id == first.Table));

        bool IsCalculatedCell(PageItemRead read) => _owner.InputPages.FirstOrDefault(p => p.Definition.Id == read.Page)?.Definition.Cells
            .FirstOrDefault(c => c.Id == read.Item)?.Kind == PageColumn.Calculated;
    }

    /// <summary>The report template's data charts of this test, drawn on its card from the live values.</summary>
    public List<TestChartViewModel> Charts { get; } = new();

    /// <summary>The formula of the test, for the card's formula box (empty for a checklist or a test without one).</summary>
    public string FormulaText => SuiteTest is { IsChecklist: false, Formula: { } formula } && !string.IsNullOrWhiteSpace(formula) ? formula : string.Empty;

    public bool HasFormula => FormulaText.Length > 0;

    /// <summary>The symbols the typeset formula shows (as on the walkthrough).</summary>
    public IFormulaSymbols? FormulaSymbols => _owner.Walkthrough.ElementAtOrDefault(Index)?.CalculationSymbols;

    /// <summary>"Criteria: … · reference": the card's line under the name.</summary>
    public string CriteriaLine => string.Join(" · ", new[] { string.IsNullOrWhiteSpace(Criteria) ? null : $"Criteria: {Criteria}", Reference.NullIfBlank() }
        .Where(s => s is not null));

    public bool HasCriteriaLine => CriteriaLine.Length > 0;
}

/// <summary>One compact read-only table of a test card's Readings used: a page table (or a page's cells) with the values the test reads.</summary>
public sealed class ReadingsUsedTable
{
    public ReadingsUsedTable(InputPageViewModel page, PageTableViewModel? table, string title, string rowHeader,
        IReadOnlyList<string> headers, IReadOnlyList<ReadingsUsedRow> rows)
    {
        Page = page;
        Table = table;
        Title = title;
        RowHeader = rowHeader;
        Headers = headers;
        Rows = rows;
    }

    public InputPageViewModel Page { get; }
    public PageTableViewModel? Table { get; }
    public string Title { get; }
    public string RowHeader { get; }
    public IReadOnlyList<string> Headers { get; }
    public IReadOnlyList<ReadingsUsedRow> Rows { get; }
    public bool HasRows => Rows.Count > 0;
    public bool IsEmpty => Rows.Count == 0;

    /// <summary>True when two Readings used lists show the same tables, headers, rows and values (nothing to redraw).</summary>
    internal static bool SameValues(IReadOnlyList<ReadingsUsedTable> a, IReadOnlyList<ReadingsUsedTable> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Title == p.Second.Title && p.First.RowHeader == p.Second.RowHeader
            && p.First.Headers.SequenceEqual(p.Second.Headers) && p.First.Rows.Count == p.Second.Rows.Count
            && p.First.Rows.Zip(p.Second.Rows).All(r => r.First.Label == r.Second.Label && r.First.Values.SequenceEqual(r.Second.Values)));
}

/// <summary>One row of a Readings used table: the row's label and the values of the columns read.</summary>
public sealed record ReadingsUsedRow(string Label, IReadOnlyList<string> Values);

/// <summary>A data chart of the report template drawn on a test card, from the live session values (same series, lines and kind as the report).</summary>
public sealed partial class TestChartViewModel : ObservableObject
{
    private readonly string _accent;

    /// <summary>The tests whose results the chart's formulas name ({test.x.result}): a change of their readings redraws it.</summary>
    private readonly HashSet<string> _namedTests;

    internal TestChartViewModel(ReportBlock block, string accent, IEnumerable<string>? namedTests = null)
    {
        Block = block;
        _accent = accent;
        _namedTests = new HashSet<string>(namedTests ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var title = block.Str("title") ?? string.Empty;
        Title = title.Contains('{') ? string.Empty : title.Trim();
        Plot = new ChartPlot(DataChartBlock.KindOf(block), Array.Empty<ChartSeries>(), Array.Empty<ChartReference>());
    }

    internal ReportBlock Block { get; }

    public string Title { get; }
    public bool HasTitle => Title.Length > 0;
    public string Kind => Plot.Kind;
    public string XLabel => Block.Str("xLabel") ?? string.Empty;
    public string YLabel => Block.Str("yLabel") ?? string.Empty;

    /// <summary>The chart as last worked out: its series and reference lines.</summary>
    internal ChartPlot Plot { get; private set; }

    /// <summary>How many points the series hold now.</summary>
    public int PointCount => Plot.Series.Sum(s => s.Points.Count);

    /// <summary>The chart is drawn once it has more than one data point.</summary>
    public bool HasData => PointCount > 1;

    /// <summary>Raised after the values changed, so the drawing redraws.</summary>
    public event Action? Changed;

    /// <summary>True when the chart names the result of one of these tests (or of a test of the same for-each kind).</summary>
    internal bool NamesAnyOf(IEnumerable<string> tests) => tests.Any(t => _namedTests.Contains(t) || _namedTests.Contains(ForEachKinds.BaseId(t)));

    internal void Update(FormulaScope scope)
    {
        Plot = DataChartBlock.Plot(Block, scope, _accent);
        OnPropertyChanged(nameof(PointCount));
        OnPropertyChanged(nameof(HasData));
        Changed?.Invoke();
    }
}

