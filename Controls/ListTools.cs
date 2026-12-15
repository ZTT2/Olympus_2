using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Models.Lists;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
///     What every list can do (QOL Q3, Q52, Q53, Q54, Q4), switched on for every <see cref="TreeDataGrid" /> by a style:
///     Ctrl+C copies the selected rows (the shown rows when none is selected) with their headers as a table (HTML and
///     tab-separated text); Ctrl+P saves the list as a PDF; Shift+click on a header adds a sort level; the small button in a
///     header (or a right-click on it) opens the column's values to filter by; with two or more rows selected the grid's
///     statistics bar shows the figures of a number column. All of them read the grid as a <see cref="ListSnapshot" />
///     (<see cref="ListGridAdapter" />). Keys typed in a text box keep their usual meaning. A page names its list with
///     <see cref="TitleProperty" /> (otherwise the grid's automation name) and may name its filter bar with
///     <see cref="FilterStateProperty" /> (otherwise the <c>Filters</c> property of its data context is used), so that its
///     Clear all also clears the column filters.
/// </summary>
public sealed partial class ListTools : AvaloniaObject
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<ListTools, TreeDataGrid, bool>("IsEnabled");

    /// <summary>The list's name for the copied table's toast and the printed heading ("Units", "Follow-ups").</summary>
    public static readonly AttachedProperty<string?> TitleProperty =
        AvaloniaProperty.RegisterAttached<ListTools, TreeDataGrid, string?>("Title");

    /// <summary>The page's filter bar state, when it is not the data context's <c>Filters</c>.</summary>
    public static readonly AttachedProperty<FilterBarState?> FilterStateProperty =
        AvaloniaProperty.RegisterAttached<ListTools, TreeDataGrid, FilterBarState?>("FilterState");

    private static readonly AttachedProperty<ListToolsState?> StateProperty =
        AvaloniaProperty.RegisterAttached<ListTools, TreeDataGrid, ListToolsState?>("State");

    static ListTools()
    {
        RegisterSource();
        RegisterStats();
        IsEnabledProperty.Changed.AddClassHandler<TreeDataGrid>((grid, e) =>
        {
            if (e.NewValue is true) Hook(grid);
        });
        FilterStateProperty.Changed.AddClassHandler<TreeDataGrid>((grid, _) => StateOf(grid)?.BindFilterBar());
    }

    private ListTools()
    {
    }

    static partial void RegisterSource();
    static partial void RegisterStats();

    public static bool GetIsEnabled(TreeDataGrid grid) => grid.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(TreeDataGrid grid, bool value) => grid.SetValue(IsEnabledProperty, value);
    public static string? GetTitle(TreeDataGrid grid) => grid.GetValue(TitleProperty);
    public static void SetTitle(TreeDataGrid grid, string? value) => grid.SetValue(TitleProperty, value);
    public static FilterBarState? GetFilterState(TreeDataGrid grid) => grid.GetValue(FilterStateProperty);
    public static void SetFilterState(TreeDataGrid grid, FilterBarState? value) => grid.SetValue(FilterStateProperty, value);

    /// <summary>The state of a grid's list tools (its sort levels and column filters); null before the grid is hooked.</summary>
    internal static ListToolsState? StateOf(TreeDataGrid grid) => grid.GetValue(StateProperty);

    private static void Hook(TreeDataGrid grid)
    {
        if (grid.GetValue(StateProperty) is not null) return;
        var state = new ListToolsState(grid);
        grid.SetValue(StateProperty, state);
        // Tunnel: the shortcut and the Shift+click are seen before the grid's own handling can take them.
        grid.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        grid.AddHandler(InputElement.KeyDownEvent, OnScheduleKey, RoutingStrategies.Tunnel);
        grid.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel, true);
        grid.AddHandler(Control.ContextRequestedEvent, OnContextRequested, RoutingStrategies.Tunnel);
        state.Attach();
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || sender is not TreeDataGrid grid || e.KeyModifiers != KeyModifiers.Control) return;
        // A text box keeps its own Ctrl+C (and any other key it takes).
        if (e.Source is TextBox) return;
        switch (e.Key)
        {
            case Key.C:
                e.Handled = true;
                _ = CopyAsync(grid);
                break;
            case Key.P:
                e.Handled = true;
                _ = PrintAsync(grid);
                break;
        }
    }

    // Ctrl+Shift+E: Schedule this list.
    private static void OnScheduleKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.E || e.KeyModifiers != (KeyModifiers.Control | KeyModifiers.Shift) || e.Source is TextBox) return;
        if (sender is TreeDataGrid grid) { e.Handled = true; ScheduleList(Snapshot(grid, selectedOnly: false, out _), grid); }
        else if (sender is Control control) { e.Handled = true; ScheduleList(SnapshotOf(control, selectedOnly: false), control); }
    }

    private static void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not TreeDataGrid grid || StateOf(grid) is not { } state) return;
        if (!e.GetCurrentPoint(grid).Properties.IsLeftButtonPressed) return;
        NoteStatsColumn(grid, e);
        if ((e.Source as Visual)?.FindAncestorOfType<TreeDataGridColumnHeader>(true) is not { } header) return;
        // A click on a header's own filter button is that button's.
        if ((e.Source as Visual)?.FindAncestorOfType<Button>(true) is { } button && !ReferenceEquals(button, header)) return;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = state.AddSortLevel(header.ColumnIndex);
            return;
        }

    }

    private static void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not TreeDataGrid grid || StateOf(grid) is not { } state) return;
        if ((e.Source as Visual)?.FindAncestorOfType<TreeDataGridColumnHeader>(true) is not { } header) return;
        e.Handled = state.OpenFilter(header.ColumnIndex, header);
    }
}

/// <summary>The sort levels and column filters of one grid, and the glue between them and the grid's source.</summary>
internal sealed partial class ListToolsState
{
    private readonly TreeDataGrid _grid;
    private ListGridAdapter? _adapter;
    private FilterBarState? _filterBar;
    private INotifyCollectionChanged? _columns;
    private INotifyCollectionChanged? _items;

    public ListToolsState(TreeDataGrid grid)
    {
        _grid = grid;
        Filters.Changed += (_, _) => OnFiltersChanged();
    }

    public MultiSort Sort { get; } = new();

    public ColumnFilters Filters { get; } = new();

    public ListGridAdapter? Adapter => _adapter;

    public void Attach()
    {
        _grid.PropertyChanged += (_, e) =>
        {
            if (e.Property == TreeDataGrid.SourceProperty) SourceChanged();
        };
        _grid.AttachedToVisualTree += (_, _) => BindFilterBar();
        _grid.DataContextChanged += (_, _) => BindFilterBar();
        SourceChanged();
    }

    private void SourceChanged()
    {
        if (_columns is not null) _columns.CollectionChanged -= OnColumnsChanged;
        _columns = null;
        if (_adapter is not null) _adapter.Sorted -= OnSorted;
        if (_items is not null) _items.CollectionChanged -= OnItemsChanged;
        _items = null;
        _adapter = ListGridAdapter.For(_grid);
        Sort.Clear();
        Filters.ClearAll();
        if (_adapter is null) return;
        _adapter.Sorted += OnSorted;
        _adapter.SelectionChanged += RefreshStats;
        _items = _adapter.ChangingItems;
        if (_items is not null) _items.CollectionChanged += OnItemsChanged;
        _columns = _adapter.Source.Columns as INotifyCollectionChanged;
        if (_columns is not null) _columns.CollectionChanged += OnColumnsChanged;
        DecorateHeaders();
        if (_adapter.CurrentSort() is { } current) Sort.Reset(current.Header, current.Direction);
        RefreshHeaders();
    }

    private bool _refreshing;

    // Rows added or removed under a filter: the source's own filter does not look at them, so it is run again once the change is through.
    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if ((!Filters.IsActive && Sort.Levels.Count < 2) || _refreshing) return;
        _refreshing = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _refreshing = false;
            if (Filters.IsActive) _adapter?.RefreshFilter();
            if (Sort.Levels.Count > 1) _adapter?.ApplySort(Sort);
        });
    }

    private void OnColumnsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        DecorateHeaders();
        RefreshHeaders();
    }

    // ------------------------------------------------------------------ headers

    /// <summary>Gives every column a <see cref="ListHeader" /> as its header (the text, the sort level and the filter button).</summary>
    private void DecorateHeaders()
    {
        if (_adapter is null) return;
        foreach (var column in _adapter.Source.Columns)
        {
            var target = HeaderOwner(column) ?? column;
            if (target.Header is ListHeader) continue;
            var header = new ListHeader(target.Header?.ToString() ?? string.Empty);
            header.FilterRequested += (h, anchor) => OpenFilter(h.Text, anchor);
            SetHeader(target, header);
        }
    }

    // The header setter is on the column classes (the IColumn interface only reads it); a grouped list's first column keeps its header in the column inside.
    private static IColumn? HeaderOwner(object column)
    {
        var inner = column.GetType().GetProperty("Inner", BindingFlags.Public | BindingFlags.Instance)?.GetValue(column);
        return inner as IColumn;
    }

    private static void SetHeader(IColumn column, ListHeader header)
    {
        var property = column.GetType().GetProperty("Header", BindingFlags.Public | BindingFlags.Instance);
        if (property?.GetSetMethod() is { } setter) setter.Invoke(column, [header]);
    }

    /// <summary>Shows the sort level numbers (only when two or more columns sort) and the filter marks on the headers.</summary>
    public void RefreshHeaders()
    {
        if (_adapter is null) return;
        foreach (var column in _adapter.Source.Columns)
        {
            var header = (HeaderOwner(column) ?? column).Header as ListHeader;
            if (header is null) continue;
            header.Level = Sort.Levels.Count > 1 ? Sort.NumberOf(header.Text) : 0;
            header.IsFiltered = Filters.Has(header.Text);
        }
    }

    // ------------------------------------------------------------------ sort

    /// <summary>Shift+click: adds the column as a sort level and sorts. True when the click was taken.</summary>
    public bool AddSortLevel(int columnIndex)
    {
        if (_adapter is null || HeaderAt(columnIndex) is not { } header || !_adapter.CanSort(header)) return false;
        if (Sort.IsEmpty && _adapter.CurrentSort() is { } current) Sort.Reset(current.Header, current.Direction);
        Sort.Add(header);
        _adapter.ApplySort(Sort);
        RefreshHeaders();
        return true;
    }

    private void OnSorted()
    {
        if (_adapter is null || _adapter.Applying) return;
        // The source sorted by one column (a plain click, or code): that column is the only level.
        if (_adapter.CurrentSort() is { } current) Sort.Reset(current.Header, current.Direction);
        else Sort.Clear();
        RefreshHeaders();
    }

    private string? HeaderAt(int index)
    {
        if (_adapter is null) return null;
        var headers = _adapter.Headers;
        return index >= 0 && index < headers.Count ? headers[index] : null;
    }

    // ------------------------------------------------------------------ filters

    private void OnFiltersChanged()
    {
        _adapter?.ApplyFilter(Filters);
        RefreshHeaders();
        _filterBar?.SetColumnFilters(this, Filters.Columns.Count);
    }

    internal void BindFilterBar()
    {
        var found = ListTools.GetFilterState(_grid) ?? FindFilterBar();
        if (ReferenceEquals(found, _filterBar)) return;
        if (_filterBar is not null)
        {
            _filterBar.ColumnFiltersClearRequested -= OnClearRequested;
            _filterBar.SetColumnFilters(this, 0);
        }

        _filterBar = found;
        if (_filterBar is null) return;
        _filterBar.ColumnFiltersClearRequested += OnClearRequested;
        _filterBar.SetColumnFilters(this, Filters.Columns.Count);
    }

    private FilterBarState? FindFilterBar()
    {
        for (StyledElement? element = _grid; element is not null; element = element.Parent)
            if (element.DataContext?.GetType().GetProperty("Filters", BindingFlags.Public | BindingFlags.Instance)?.GetValue(element.DataContext) is FilterBarState state)
                return state;
        return null;
    }

    private void OnClearRequested(object? sender, EventArgs e) => Filters.ClearAll();

    /// <summary>The page's filter bar the grid found (null when it has none).</summary>
    public FilterBarState? FilterBar => _filterBar ?? ListTools.GetFilterState(_grid) ?? FindFilterBar();

    /// <summary>Opens the values of the column at <paramref name="columnIndex" /> below <paramref name="anchor" />.</summary>
    public bool OpenFilter(int columnIndex, Control anchor) => HeaderAt(columnIndex) is { } header && OpenFilter(header, anchor);

    public string TitleText => ListTools.GetTitle(_grid) is { Length: > 0 } title
        ? title
        : AutomationProperties.GetName(_grid) is { Length: > 0 } name ? name : "List";
}
