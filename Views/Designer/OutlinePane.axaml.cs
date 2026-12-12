using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// One line of the outline list: a section header or a suite test. The list is flat so one selection spans every section.
/// </summary>
internal sealed class OutlineRow
{
    /// <summary>A section header row for <paramref name="section"/>.</summary>
    public OutlineRow(string section, OutlineSectionViewModel? group = null)
    {
        Section = section;
        Group = group;
    }

    /// <summary>The group a header row stands for (its collapse and rename state); null on a test row.</summary>
    public OutlineSectionViewModel? Group { get; }

    /// <summary>A suite test row in <paramref name="section"/>.</summary>
    public OutlineRow(string section, SuiteTest test, string origin = ResolvedOrigin.Base, SampleResult? sample = null)
    {
        Section = section;
        Test = test;
        Origin = origin;
        Sample = sample;
    }

    /// <summary>The test's sample result (the chip), or null when none was worked out.</summary>
    public SampleResult? Sample { get; }

    /// <summary>True when the row shows a sample result chip.</summary>
    public bool HasSample => Sample is not null;

    /// <summary>The chip text: the sample result, else its status (for example "Not performed").</summary>
    public string SampleText => Sample is null ? string.Empty : string.IsNullOrWhiteSpace(Sample.Text) ? Sample.Status : Sample.Text;

    /// <summary>True when the sample result passes (the chip is green).</summary>
    public bool IsSamplePass => Sample?.Status == TestStatus.Pass;

    /// <summary>True when the sample result fails (the chip is red).</summary>
    public bool IsSampleFail => Sample?.Status == TestStatus.Fail;

    /// <summary>True when the sample result neither passes nor fails (Recorded, Not performed…): a grey chip.</summary>
    public bool IsSampleNeutral => !IsSamplePass && !IsSampleFail;

    /// <summary>The chip's tooltip.</summary>
    public string SampleTip => Sample is null ? string.Empty
        : Sample.Status == SampleResult.CheckingStatus ? "Working this test's sample result out again after your edit"
        : $"Sample result: {SampleText} ({Sample.Status}), from the sample readings and the input pages' sample values";

    /// <summary>Where the suite test came from in the chosen scope (a <see cref="ResolvedOrigin"/> value); "base" outside an override layer.</summary>
    public string Origin { get; } = ResolvedOrigin.Base;

    /// <summary>True when a make layer set this suite test; the row is tinted.</summary>
    public bool IsMake => Test != null && Origin == ResolvedOrigin.Make;

    /// <summary>True when a model layer set this suite test; the row is tinted.</summary>
    public bool IsModel => Test != null && Origin == ResolvedOrigin.Model;

    /// <summary>The section this row belongs to.</summary>
    public string Section { get; }

    /// <summary>The suite test; null on a section header.</summary>
    public SuiteTest? Test { get; }

    /// <summary>True on a section header.</summary>
    public bool IsHeader => Test == null;

    /// <summary>The section name on a header, empty on a test row.</summary>
    public string HeaderText => Test == null ? Section : string.Empty;

    /// <summary>The suite test name; empty on a header.</summary>
    public string Title => Test?.Name ?? string.Empty;

    /// <summary>The suite test id; empty on a header.</summary>
    public string Hint => Test?.Id ?? string.Empty;
}

/// <summary>Where a row of the outline list sits, in the coordinates of the pane's list area (used to work out a drop position).</summary>
/// <param name="Section">The section the row belongs to.</param>
/// <param name="IsHeader">True for a section header, false for a suite test.</param>
/// <param name="IndexInSection">The suite test's position among its section's tests (0-based); 0 for a header.</param>
/// <param name="Top">The row's top edge.</param>
/// <param name="Height">The row's height.</param>
public readonly record struct OutlineRowSlot(string Section, bool IsHeader, int IndexInSection, double Top, double Height);

/// <summary>Where a dragged suite test would land: the section, the position among that section's tests, and the y of the drop indicator line.</summary>
/// <param name="Section">The target section name.</param>
/// <param name="Index">The position among the target section's tests, counted with the dragged test still in place.</param>
/// <param name="LineY">The y of the drop indicator line.</param>
public readonly record struct OutlineDropTarget(string Section, int Index, double LineY);

/// <summary>Where a dragged group would land: its position among the groups (counted with the dragged group still in place) and the y of the drop line.</summary>
public readonly record struct OutlineGroupDropTarget(int Index, double LineY);

/// <summary>
/// The outline pane of the test designer: the suite tests of a suite definition grouped by section, as one list (the ribbon of the
/// Tests and Outline screen holds Add Test, Duplicate and Remove; the Find Tests tab holds the text filter). A suite test is
/// reordered by dragging it (a line shows where it lands) or with Alt+Up and Alt+Down; a whole group is moved by dragging its
/// header. Dragging is off while the view model's <c>Filter</c> is set (only tests set it), because positions in a filtered list are
/// not positions in the suite. Enter or F2 on a group header starts its rename.
/// </summary>
public partial class OutlinePane : UserControl
{
    private static readonly DataFormat<string> TestFormat = DataFormat.CreateInProcessFormat<string>("olympus.outline-test");
    private static readonly DataFormat<string> GroupFormat = DataFormat.CreateInProcessFormat<string>("olympus.outline-group");

    private OutlineViewModel? _vm;
    private List<OutlineRow> _rows = new();
    private readonly List<OutlineSectionViewModel> _watched = new();
    private bool _syncing;
    private bool _restoreFocus;
    private bool _focusPosted;
    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private SuiteTest? _pressTest;
    private string? _pressGroup;
    private OutlineSectionViewModel? _keyHeader;   // the group header last pressed; a header is never the selection, so Enter needs this

    /// <summary>Creates the pane.</summary>
    public OutlinePane()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPaneKeyDown, RoutingStrategies.Tunnel);
        RowList.SelectionChanged += OnRowSelectionChanged;
        RowList.AddHandler(PointerPressedEvent, OnPointerPressedOnRow, RoutingStrategies.Tunnel);
        RowList.AddHandler(PointerMovedEvent, OnPointerMovedOnRow, RoutingStrategies.Tunnel, handledEventsToo: true);
        RowList.AddHandler(PointerReleasedEvent, OnPointerEnded, RoutingStrategies.Tunnel, handledEventsToo: true);
        RowList.AddHandler(PointerCaptureLostEvent, OnPointerEnded, RoutingStrategies.Direct);
        DragDrop.SetAllowDrop(Host, true);
        Host.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        Host.AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        Host.AddHandler(DragDrop.DropEvent, OnDrop);
        DataContextChanged += (_, _) => Attach(DataContext as OutlineViewModel);
        Attach(DataContext as OutlineViewModel);
    }

    /// <summary>
    /// Works out where a dragged suite test lands when the pointer is at <paramref name="y"/> over <paramref name="rows"/>
    /// (in top-to-bottom order): over a section header, the start of that section; in the upper half of a test row, before it;
    /// in the lower half, after it; below every row, the end of the last section. Null when there are no rows.
    /// </summary>
    public static OutlineDropTarget? DropTargetFor(IReadOnlyList<OutlineRowSlot> rows, double y)
    {
        if (rows.Count == 0) return null;
        foreach (var row in rows)
        {
            var bottom = row.Top + row.Height;
            if (y >= bottom) continue;
            if (row.IsHeader) return new OutlineDropTarget(row.Section, 0, bottom);
            return y < row.Top + row.Height / 2
                ? new OutlineDropTarget(row.Section, row.IndexInSection, row.Top)
                : new OutlineDropTarget(row.Section, row.IndexInSection + 1, bottom);
        }
        var last = rows[^1];
        var count = rows.Where(r => !r.IsHeader && r.Section == last.Section).Select(r => r.IndexInSection + 1).DefaultIfEmpty(0).Max();
        return new OutlineDropTarget(last.Section, count, last.Top + last.Height);
    }

    /// <summary>
    /// The index to give <c>OutlineViewModel.MoveTest</c> for a drop at <paramref name="target"/>: that method counts the target
    /// section without the moved test, so a test dragged further down its own section lands one place earlier.
    /// </summary>
    public static int MoveIndex(string sourceSection, int sourceIndex, OutlineDropTarget target) =>
        sourceSection == target.Section && sourceIndex < target.Index ? target.Index - 1 : target.Index;

    /// <summary>
    /// Works out where a dragged group lands when the pointer is at <paramref name="y"/> over <paramref name="rows"/> (top to
    /// bottom): in the upper half of a group (its header and test rows), before it; in the lower half, after it; below every row,
    /// after the last group. Null when there are no rows.
    /// </summary>
    public static OutlineGroupDropTarget? GroupDropTargetFor(IReadOnlyList<OutlineRowSlot> rows, double y)
    {
        if (rows.Count == 0) return null;
        var spans = new List<(double Top, double Bottom)>();
        foreach (var row in rows)
        {
            if (row.IsHeader || spans.Count == 0) spans.Add((row.Top, row.Top + row.Height));
            else spans[^1] = (spans[^1].Top, row.Top + row.Height);
        }
        for (var i = 0; i < spans.Count; i++)
        {
            var (top, bottom) = spans[i];
            if (y >= bottom) continue;
            return y < (top + bottom) / 2 ? new OutlineGroupDropTarget(i, top) : new OutlineGroupDropTarget(i + 1, bottom);
        }
        return new OutlineGroupDropTarget(spans.Count, spans[^1].Bottom);
    }

    /// <summary>The index to give <c>OutlineViewModel.MoveGroup</c>: that method counts without the moved group, so a group dragged down lands one place earlier.</summary>
    public static int GroupMoveIndex(int sourceIndex, OutlineGroupDropTarget target) =>
        sourceIndex < target.Index ? target.Index - 1 : target.Index;

    /// <summary>Hosted one screen at a time (TST-03): a pane taken off screen lets go of its outline, and takes it again when shown.</summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Attach(null);
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Attach(DataContext as OutlineViewModel);
    }

    private void Attach(OutlineViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm != null)
        {
            _vm.Sections.CollectionChanged -= OnSectionsChanged;
            _vm.PropertyChanged -= OnVmPropertyChanged;
        }
        _vm = vm;
        if (_vm != null)
        {
            _vm.Sections.CollectionChanged += OnSectionsChanged;
            _vm.PropertyChanged += OnVmPropertyChanged;
        }
        RebuildRows();
    }

    private void OnSectionsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildRows();

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OutlineViewModel.SelectedTest)) SelectCurrentRow();
        else if (e.PropertyName == nameof(OutlineViewModel.Samples)) RebuildRows();
    }

    private void OnGroupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not OutlineSectionViewModel group) return;
        if (e.PropertyName == nameof(OutlineSectionViewModel.IsExpanded))
        {
            // Expanding or collapsing adds or removes the group's test rows; a selected test of a collapsed group is not shown.
            RebuildRows();
        }
        else if (e.PropertyName == nameof(OutlineSectionViewModel.IsRenaming) && group.IsRenaming)
        {
            Dispatcher.UIThread.Post(() =>
            {
                SyncRenameBoxes();
                FocusRenameBox(group);
            }, DispatcherPriority.Loaded);
        }
        else if (e.PropertyName == nameof(OutlineSectionViewModel.IsRenaming))
        {
            SyncRenameBoxes();
        }
    }

    /// <summary>The rename box exists only while its group is renaming: creates it in the header's host, or empties the host.</summary>
    private void SyncRenameBoxes()
    {
        foreach (var row in _rows.Where(r => r.Group != null))
        {
            if (RowList.ContainerFromItem(row) is not Control container) continue;
            var host = container.GetVisualDescendants().OfType<ContentControl>().FirstOrDefault(c => c.Classes.Contains("RenameHost"));
            if (host == null) continue;
            var group = row.Group!;
            if (!group.IsRenaming)
            {
                host.Content = null;
                continue;
            }
            if (host.Content is TextBox) continue;
            var box = new TextBox { Text = group.EditName, DataContext = row };
            box.TextChanged += (_, _) => group.EditName = box.Text ?? string.Empty;
            host.Content = box;
        }
    }

    /// <summary>Puts the keyboard in the rename box of <paramref name="group"/>'s header row, with the name selected.</summary>
    private void FocusRenameBox(OutlineSectionViewModel group)
    {
        var row = _rows.FirstOrDefault(r => ReferenceEquals(r.Group, group));
        if (row == null || RowList.ContainerFromItem(row) is not Control container) return;
        var box = container.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
        if (box == null) return;
        box.Focus();
        box.SelectAll();
    }

    /// <summary>Rebuilds the flat row list from the sections, keeps the selection and, when the list had the focus, gives it back to the selected row.</summary>
    private void RebuildRows()
    {
        var hadFocus = RowList.IsKeyboardFocusWithin;
        _rows = new List<OutlineRow>();
        foreach (var w in _watched) w.PropertyChanged -= OnGroupChanged;
        _watched.Clear();
        if (_vm != null)
        {
            foreach (var section in _vm.Sections)
            {
                section.PropertyChanged += OnGroupChanged;
                _watched.Add(section);
            }
        }
        if (_vm != null)
        {
            foreach (var section in _vm.Sections)
            {
                _rows.Add(new OutlineRow(section.Name, section));
                if (!section.IsExpanded) continue;   // a collapsed group lists no tests: none to select, drag onto or walk to
                foreach (var test in section.Tests) _rows.Add(new OutlineRow(section.Name, test, _vm.OriginOf(test.Id), _vm.SampleOf(test.Id)));
            }
        }
        _syncing = true;
        try
        {
            RowList.ItemsSource = _rows;
        }
        finally
        {
            _syncing = false;
        }
        SelectCurrentRow();
        Dispatcher.UIThread.Post(SyncRenameBoxes, DispatcherPriority.Loaded);
        if (hadFocus) _restoreFocus = true;
        if (_restoreFocus && !_focusPosted)
        {
            // Replacing the rows removed the focused row: once the new rows exist, focus the selected one (looked up then, so a
            // second rebuild before this runs is covered too).
            _focusPosted = true;
            Dispatcher.UIThread.Post(() =>
            {
                _focusPosted = false;
                _restoreFocus = false;
                if (RowList.SelectedItem is { } selected && RowList.ContainerFromItem(selected) is { } container) container.Focus();
            }, DispatcherPriority.Loaded);
        }
    }

    /// <summary>Selects the list row of the view model's selected test (none when it is not shown) and scrolls it into view.</summary>
    private void SelectCurrentRow()
    {
        var test = _vm?.SelectedTest;
        var row = test == null ? null : _rows.FirstOrDefault(r => ReferenceEquals(r.Test, test));
        if (ReferenceEquals(RowList.SelectedItem, row)) return;
        _syncing = true;
        try
        {
            RowList.SelectedItem = row;
        }
        finally
        {
            _syncing = false;
        }
        if (row != null) Dispatcher.UIThread.Post(() => RowList.ScrollIntoView(row), DispatcherPriority.Loaded);
    }

    private void OnRowSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _vm == null) return;
        if (RowList.SelectedItem is OutlineRow { IsHeader: true })
        {
            // A section header cannot be selected: go back to the selected test's row.
            SelectCurrentRow();
            if (RowList.SelectedItem is OutlineRow { IsHeader: true }) RowList.SelectedItem = null;
            return;
        }
        // SUI.09: Shift or Ctrl with a click selects several tests; a header row in the selection is dropped.
        var selected = RowList.SelectedItems?.OfType<OutlineRow>().Where(r => r.Test != null).Select(r => r.Test!).ToList() ?? new List<SuiteTest>();
        _vm.SetSelectedTests(selected.Count > 1 ? selected : Array.Empty<SuiteTest>());
        var test = (RowList.SelectedItem as OutlineRow)?.Test;
        if (test != null) _keyHeader = null;   // a test row was chosen: Enter and F2 act on its group again
        if (!ReferenceEquals(_vm.SelectedTest, test)) _vm.SelectedTest = test;
    }

    private void OnPaneKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _vm == null) return;
        if (e.Source is TextBox { DataContext: OutlineRow { Group: { IsRenaming: true } renaming } } && e.KeyModifiers == KeyModifiers.None)
        {
            // The rename box of a group header: Enter commits (a refused name keeps the box open), Esc cancels.
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                _vm.CommitRename(renaming);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _vm.CancelRename(renaming);
            }
            return;
        }
        if (e.Source is TextBox) return;   // typing in the filter or a rename box is not a list shortcut
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Enter or Key.F2
            && ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as OutlineRow)?.Group is var focused
            && (focused ?? _keyHeader) is { } header && _vm.Sections.Contains(header))
        {
            // Enter or F2 on a group header (focused, or the last one pressed): rename that group. A header row is never the
            // selection, so the key cannot go through the selected test.
            e.Handled = true;
            _vm.BeginRename(header);
            return;
        }
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Left or Key.Right or Key.F2)
        {
            var done = e.Key switch
            {
                Key.Left => _vm.CollapseSelectedGroup(),
                Key.Right => _vm.ExpandSelectedGroup(),
                _ => _vm.RenameSelectedGroup()
            };
            if (done) e.Handled = true;
            return;
        }
        if (e.KeyModifiers != KeyModifiers.Alt || e.Key is not (Key.Up or Key.Down)) return;
        e.Handled = true;
        _vm.MoveSelected(e.Key == Key.Up ? -1 : 1);
    }

    // ---- drag to reorder (follows ViewerSeriesTab: 4 px threshold, the press kept for DoDragDropAsync) ----

    private void OnPointerPressedOnRow(object? sender, PointerPressedEventArgs e)
    {
        ClearPress();
        if (_vm == null || !string.IsNullOrWhiteSpace(_vm.Filter)) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var item = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if (item?.DataContext is not OutlineRow row) return;
        _keyHeader = row.Group;
        // A header row is not focusable (arrow keys skip it), so a click on it leaves the focus elsewhere. Once the click is done,
        // focus the selected test's row (or the list) so Enter and F2 reach this pane and act on the remembered header.
        if (row.Group != null && (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) == null)
            Dispatcher.UIThread.Post(() =>
            {
                if (RowList.SelectedItem is { } selected && RowList.ContainerFromItem(selected) is { } container) container.Focus();
                else RowList.Focus();
            }, DispatcherPriority.Input);
        if (row.Test == null && row.Group is not { IsRenaming: false }) return;   // a header being renamed is a text box, not a handle
        if ((e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) != null) return;   // a button on the row (Edit Test) is a click, never a drag handle (A27-17)
        _press = e;
        _pressAt = e.GetPosition(this);
        _pressTest = row.Test;
        _pressGroup = row.Test == null ? row.Section : null;
    }

    private async void OnPointerMovedOnRow(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || (_pressTest == null && _pressGroup == null)) return;
        if (!DragThreshold.Exceeded(_pressAt, e.GetPosition(this))) return;
        var data = new DataTransfer();
        data.Add(_pressTest is { } test ? DataTransferItem.Create(TestFormat, test.Id) : DataTransferItem.Create(GroupFormat, _pressGroup!));
        ClearPress();
        await DragStart.RunAsync(press, data, DragDropEffects.Move, () => DropLine.IsVisible = false);
    }

    private void OnPointerEnded(object? sender, RoutedEventArgs e) => ClearPress();

    private void ClearPress()
    {
        _press = null;
        _pressTest = null;
        _pressGroup = null;
    }

    /// <summary>The rows' current places in the list area, top to bottom.</summary>
    private List<OutlineRowSlot> RowSlots()
    {
        var slots = new List<OutlineRowSlot>();
        var index = 0;
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row.IsHeader) index = 0;
            if (RowList.ContainerFromIndex(i) is Control container && container.TranslatePoint(new Point(0, 0), Host) is { } origin)
                slots.Add(new OutlineRowSlot(row.Section, row.IsHeader, row.IsHeader ? 0 : index, origin.Y, container.Bounds.Height));
            if (!row.IsHeader) index++;
        }
        return slots;
    }

    /// <summary>The drop position for the pointer in <paramref name="e"/>, from the rows' current places; null when the drag is not a suite test.</summary>
    private OutlineDropTarget? CurrentDropTarget(DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(TestFormat) == null) return null;
        var target = DropTargetFor(RowSlots(), e.GetPosition(Host).Y);
        // A collapsed group shows no tests, so nothing can land in it.
        if (target is { } t && _vm?.Sections.FirstOrDefault(s => s.Name == t.Section) is { IsExpanded: false }) return null;
        return target;
    }

    /// <summary>The group drop position for the pointer in <paramref name="e"/>; null when the drag is not a group.</summary>
    private OutlineGroupDropTarget? CurrentGroupDropTarget(DragEventArgs e) =>
        e.DataTransfer.TryGetValue(GroupFormat) == null ? null : GroupDropTargetFor(RowSlots(), e.GetPosition(Host).Y);

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var lineY = CurrentDropTarget(e)?.LineY ?? CurrentGroupDropTarget(e)?.LineY;
        if (lineY is not { } y)
        {
            DropLine.IsVisible = false;
            return;
        }
        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;
        DropLine.Margin = new Thickness(0, Math.Max(0, y - 1), 0, 0);
        DropLine.IsVisible = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => DropLine.IsVisible = false;

    private void OnDrop(object? sender, DragEventArgs e)
    {
        DropLine.IsVisible = false;
        if (_vm == null) return;
        if (e.DataTransfer.TryGetValue(GroupFormat) is { } group && CurrentGroupDropTarget(e) is { } groupTarget)
        {
            e.Handled = true;
            var from = _vm.Sections.Select(s => s.Name).ToList().IndexOf(group);
            _vm.MoveGroup(group, from < 0 ? groupTarget.Index : GroupMoveIndex(from, groupTarget));
            return;
        }
        if (e.DataTransfer.TryGetValue(TestFormat) is not { } id) return;
        if (CurrentDropTarget(e) is not { } target) return;
        e.Handled = true;
        var source = _vm.Sections.FirstOrDefault(s => s.Tests.Any(t => t.Id == id));
        var sourceIndex = source == null ? -1 : source.Tests.ToList().FindIndex(t => t.Id == id);
        _vm.MoveTest(id, target.Section, source == null ? target.Index : MoveIndex(source.Name, sourceIndex, target));
    }
}
