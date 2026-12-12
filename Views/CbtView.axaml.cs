using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Lucide.Avalonia;
using Olympus_2.Controls;
using Olympus_2.Models.Cbt;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The CBT page. The code-behind moves a block by drag: an editor presses a block's handle (Border.CbtGrip) and drags; a line shows
/// where it lands (above a block in its upper half, below it in its lower half), and the drop saves the new place. It also shows the
/// Add menu under the header's Add button (a click or Ctrl+N), selects the row a click lands on in the Page view, and gives the
/// selected row its keys where a focused row button would take them (Enter opens, F2 edits, Delete deletes; CBT-07).
/// </summary>
public partial class CbtView : UserControl
{
    private static readonly DataFormat<string> BlockFormat = DataFormat.CreateInProcessFormat<string>("olympus.cbt-block");

    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private CbtItemViewModel? _pressItem;
    private CbtItemViewModel? _marked;

    public CbtView()
    {
        InitializeComponent();
        DragDrop.SetAllowDrop(BlockList, true);
        BlockList.AddHandler(PointerPressedEvent, OnBlockPointerPressed, RoutingStrategies.Tunnel);
        BlockList.AddHandler(PointerMovedEvent, OnBlockPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        BlockList.AddHandler(PointerReleasedEvent, OnPointerEnded, RoutingStrategies.Tunnel, handledEventsToo: true);
        BlockList.AddHandler(PointerCaptureLostEvent, OnPointerEnded, RoutingStrategies.Direct);
        BlockList.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        BlockList.AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        BlockList.AddHandler(DragDrop.DropEvent, OnDrop);
        BlockList.AddHandler(PointerPressedEvent, OnBlockPressedSelect, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnRowKeyDown, RoutingStrategies.Tunnel);
        PageScroll.ScrollChanged += (_, _) => LoadSeenBlocks();
        BlockList.LayoutUpdated += (_, _) => LoadSeenBlocks();
    }

    /// <summary>
    /// Loads the pictures and draws the Typst pages of the blocks within one screen of the viewport (CBT-05); the others wait with a
    /// skeleton. Loading is once per block, so this is cheap to call on every scroll and layout pass.
    /// </summary>
    private void LoadSeenBlocks()
    {
        if (!BlockList.IsEffectivelyVisible) return;
        var height = PageScroll.Viewport.Height;
        if (height <= 0) return;
        foreach (var container in BlockList.GetRealizedContainers())
        {
            if (container.DataContext is not CbtItemViewModel item || container.TranslatePoint(default, PageScroll) is not { } top) continue;
            if (top.Y < height * 2 && top.Y + container.Bounds.Height > -height) item.LoadWhenSeen();
        }
    }

    private CbtViewModel? _subscribed;

    protected override void OnDataContextChanged(System.EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is not null)
        {
            _subscribed.AddMenuRequested -= OnAddMenuRequested;
            _subscribed.Sheet.PropertyChanged -= OnSheetChanged;
        }
        _subscribed = Page;
        if (_subscribed is not null)
        {
            _subscribed.AddMenuRequested += OnAddMenuRequested;
            _subscribed.Sheet.PropertyChanged += OnSheetChanged;
        }
    }

    /// <summary>A text gets the wide sheet (Source and Preview side by side); other kinds the standard width.</summary>
    private void OnSheetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SideSheetState<CbtItemEditorViewModel>.Editor) || Page?.Sheet.Editor is not { } editor) return;
        var standard = this.TryFindResource("SideSheetWidth", ActualThemeVariant, out var w) && w is double width ? width : 640;
        EditorSheet.Width = editor.IsText ? System.Math.Max(standard, Bounds.Width * 0.6) : standard;
    }

    /// <summary>The kinds Add offers, in order: (kind, menu line, icon).</summary>
    private static readonly (string Kind, string Header, LucideIconKind Icon)[] AddKinds =
    [
        (CbtKinds.Section, "Section", LucideIconKind.FolderPlus), (CbtKinds.Text, "Text", LucideIconKind.FileText),
        (CbtKinds.Video, "Video", LucideIconKind.CirclePlay), (CbtKinds.Audio, "Sound", LucideIconKind.EighthNotes),
        (CbtKinds.Picture, "Picture", LucideIconKind.Image), (CbtKinds.File, "File", LucideIconKind.Paperclip),
        (CbtKinds.Link, "Web Link", LucideIconKind.Link), (CbtKinds.Exercise, "Exercise", LucideIconKind.Target)
    ];

    /// <summary>The header's Add (or Ctrl+N): the menu of kinds under the Add button.</summary>
    private void OnAddMenuRequested(object? sender, System.EventArgs e)
    {
        if (Page is not { } page) return;
        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var (kind, header, icon) in AddKinds)
            flyout.Items.Add(new MenuItem { Header = header, Icon = new LucideIcon { Kind = icon }, Command = page.AddCommand, CommandParameter = kind });
        var anchor = Header.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "PART_PrimaryButton") ?? (Control)Header;
        flyout.ShowAt(anchor);
    }

    /// <summary>A press on a block, a section row or an addendum in the Page view selects it.</summary>
    private void OnBlockPressedSelect(object? sender, PointerPressedEventArgs e)
    {
        if (Page is not { } page || e.Source is not Visual source) return;
        if (source.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => c.DataContext is CbtItemViewModel)?.DataContext is CbtItemViewModel item)
            page.Selected = item;
    }

    /// <summary>Enter, F2 and Delete on the selected row, also while one of its buttons has the focus (text boxes keep their keys).</summary>
    private void OnRowKeyDown(object? sender, KeyEventArgs e)
    {
        if (OnResultKeyDown(e)) return;
        if (Page is not { Selected: not null } page || e.Source is not Visual source) return;
        if (source.GetSelfAndVisualAncestors().Any(v => v is TextBox or ComboBox or MenuItem)) return;
        var onRow = source.GetSelfAndVisualAncestors().Any(v => v is Button b && (b.Classes.Contains("CbtRow") || b.Classes.Contains("CbtSectionCard")));
        var inList = source.GetSelfAndVisualAncestors().Any(v => v is ScrollViewer { Name: "PageScroll" });
        if (!inList) return;
        if (KeyMap.Open.Matches(e.Key, e.KeyModifiers) && onRow) page.OpenSelectedCommand.Execute(source as Control);
        else if (KeyMap.Edit.Matches(e.Key, e.KeyModifiers)) page.EditSelectedCommand.Execute(null);
        else if (KeyMap.Delete.Matches(e.Key, e.KeyModifiers)) page.DeleteSelectedCommand.Execute(null);
        else return;
        e.Handled = true;
    }

    /// <summary>
    /// CBT.13: Up and Down step the previewed search result, from the search box or the results; Enter on the results opens it.
    /// </summary>
    private bool OnResultKeyDown(KeyEventArgs e)
    {
        if (Page is not { IsSearching: true, PreviewResults: true } page || e.Source is not Visual source || e.KeyModifiers != KeyModifiers.None) return false;
        var ancestors = source.GetSelfAndVisualAncestors().ToList();
        var inBox = ancestors.Any(v => v is TextBox) && ancestors.Any(v => ReferenceEquals(v, Filters));
        var inResults = ancestors.Any(v => ReferenceEquals(v, ResultList));
        if (!inBox && !inResults) return false;
        if (e.Key is Key.Up or Key.Down) e.Handled = page.StepResult(e.Key == Key.Down ? 1 : -1);
        else if (e.Key == Key.Enter && inResults && page.SelectedResult is not null)
        {
            page.OpenSelectedResultCommand.Execute(source as Control);
            e.Handled = true;
        }
        if (e.Handled && inResults) ResultList.ScrollIntoView(page.SelectedResult!);
        return e.Handled;
    }

    private CbtViewModel? Page => DataContext as CbtViewModel;

    /// <summary>The page block (not an addendum inside it) that holds <paramref name="source"/>: the presenter of one of the page's items.</summary>
    private ContentPresenter? PageBlockOf(object? source) => Page is { } page
        ? (source as Visual)?.GetSelfAndVisualAncestors().OfType<ContentPresenter>()
            .FirstOrDefault(p => p.DataContext is CbtItemViewModel i && page.Items.Contains(i))
        : null;

    /// <summary>A row double-clicked (either view): it opens (a single click selects it).</summary>
    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Page is { } page && sender is Control row && page.OpenItemCommand.CanExecute(row)) page.OpenItemCommand.Execute(row);
    }

    private void OnBlockPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ClearPress();
        if (Page is not { CanEdit: true } || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.Source is not Visual source) return;
        // Only the handle starts a drag: text stays selectable and buttons keep their clicks.
        if (!IsGrip(source) || PageBlockOf(source) is not { } holder || holder.DataContext is not CbtItemViewModel item) return;
        _press = e;
        _pressAt = e.GetPosition(this);
        _pressItem = item;
    }

    private static bool IsGrip(Visual source) =>
        source.GetSelfAndVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains("CbtGrip"));

    private async void OnBlockPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || _pressItem is not { } item || Page is not { } page) return;
        if (!DragThreshold.Exceeded(_pressAt, e.GetPosition(this))) return;
        ClearPress();
        var index = page.Items.IndexOf(item);
        if (index < 0) return;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(BlockFormat, index.ToString(CultureInfo.InvariantCulture)));
        await DragStart.RunAsync(press, data, DragDropEffects.Move, ClearMarker);
    }

    private void OnPointerEnded(object? sender, RoutedEventArgs e) => ClearPress();

    private void ClearPress()
    {
        _press = null;
        _pressItem = null;
    }

    /// <summary>The place a drop at the pointer gives (0 before the first block, the count after the last), and the block it marks.</summary>
    private (int Place, CbtItemViewModel Target, bool Above)? DropPlace(DragEventArgs e)
    {
        if (Page is not { } page || PageBlockOf(e.Source) is not { DataContext: CbtItemViewModel target } holder) return null;
        var index = page.Items.IndexOf(target);
        if (index < 0) return null;
        var above = e.GetPosition(holder).Y < holder.Bounds.Height / 2;
        return (above ? index : index + 1, target, above);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(BlockFormat) is null || DropPlace(e) is not { } drop)
        {
            ClearMarker();
            e.DragEffects = DragDropEffects.None;
            return;
        }
        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;
        if (_marked != drop.Target) ClearMarker();
        _marked = drop.Target;
        drop.Target.DropMarker = drop.Above ? CbtDropMarker.Above : CbtDropMarker.Below;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => ClearMarker();

    private void OnDrop(object? sender, DragEventArgs e)
    {
        ClearMarker();
        if (Page is not { } page || e.DataTransfer.TryGetValue(BlockFormat) is not { } raw || DropPlace(e) is not { } drop) return;
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var from) || from >= page.Items.Count) return;
        e.Handled = true;
        // The place counts the dragged block still where it was.
        page.MoveToPlace(page.Items[from], drop.Place > from ? drop.Place - 1 : drop.Place);
    }

    private void ClearMarker()
    {
        if (_marked is not null) _marked.DropMarker = CbtDropMarker.None;
        _marked = null;
    }
}
