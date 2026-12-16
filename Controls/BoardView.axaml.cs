using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels.Boards;

namespace Olympus_2.Controls;

/// <summary>
/// Shows a <see cref="BoardViewModel"/>: columns of cards. Its code is the pointer and keyboard work only: starting
/// a drag past the threshold, marking the column under the pointer, working out where in the column a drop lands,
/// and the keys (Enter opens, Ctrl+Left and Ctrl+Right move a card one column). Every decision is the view model's.
/// </summary>
public partial class BoardView : UserControl, IKeepsCtrlSpace
{
    /// <summary>On a card of a board with ticks, Ctrl+Space ticks the card, so the command bar leaves the key to it.</summary>
    bool IKeepsCtrlSpace.KeepsCtrlSpace(object? source) => Board is { CanCheck: true } && !IsInButton(source) && CardOf(source) is not null;

    private const string ColumnClass = "BoardColumn";

    private PointerPressedEventArgs? _press;
    private Point _pressAt;
    private BoardCardViewModel? _pressCard;
    private ListBoxItem? _pressItem;
    private Point _pressInItem;

    public BoardView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnCardPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnCardPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnPointerEnded, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, OnPointerEnded, RoutingStrategies.Direct);
        AddHandler(TappedEvent, OnTapped, RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    /// <summary>
    /// The width every column has: the board's width shared between its columns, no narrower than
    /// <c>BoardColumnMinWidth</c> (then the board scrolls sideways) and no wider than <c>BoardColumnWidth</c>.
    /// </summary>
    public static readonly StyledProperty<double> ColumnWidthProperty =
        AvaloniaProperty.Register<BoardView, double>(nameof(ColumnWidth), 420);

    public double ColumnWidth
    {
        get => GetValue(ColumnWidthProperty);
        private set => SetValue(ColumnWidthProperty, value);
    }

    private BoardViewModel? _watched;

    private BoardViewModel? Board => DataContext as BoardViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Watch(this.IsAttachedToVisualTree() ? Board : null);
        UpdateColumnWidth();
    }

    // The view follows its board only while it is on screen: a page keeps its board when the view is gone.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(Board);
        UpdateColumnWidth();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Watch(null);
    }

    private void Watch(BoardViewModel? board)
    {
        if (_watched is not null)
        {
            _watched.Columns.CollectionChanged -= OnColumnsChanged;
            _watched.Lanes.CollectionChanged -= OnColumnsChanged;
        }

        _watched = board;
        if (_watched is not null)
        {
            _watched.Columns.CollectionChanged += OnColumnsChanged;
            _watched.Lanes.CollectionChanged += OnColumnsChanged;
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateColumnWidth();
    }

    private void OnColumnsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => UpdateColumnWidth();

    private double Token(string key, double fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is double number ? number : fallback;

    private void UpdateColumnWidth()
    {
        var count = Board?.ColumnCount ?? 0;
        if (count == 0 || Bounds.Width <= 0) return;
        var gap = Token("SpaceMd", 12);
        var shared = Math.Floor((Bounds.Width - gap * (count - 1)) / count);
        ColumnWidth = Math.Clamp(shared, Token("BoardColumnMinWidth", 290), Token("BoardColumnWidth", 480));
    }

    private static BoardCardViewModel? CardOf(object? source) =>
        (source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as BoardCardViewModel;

    private static Border? ColumnBorderOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(ColumnClass));

    private static BoardColumnViewModel? ColumnOf(object? source) => ColumnBorderOf(source)?.DataContext as BoardColumnViewModel;

    private static bool IsInButton(object? source) => (source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is not null;

    // ------------------------------------------------------------------ open and keys

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (IsInButton(e.Source) || CardOf(e.Source) is not { } card) return;
        // Ctrl+click or Shift+click ticks the card for a bulk action instead of opening it (BRD.11).
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift)) != 0 && Board is { CanCheck: true } board)
        {
            board.ToggleChecked(card, extend: (e.KeyModifiers & KeyModifiers.Shift) != 0);
            return;
        }

        if (card.OpenCommand?.CanExecute(card) == true) card.OpenCommand.Execute(card);
    }

    /// <summary>Adds the card owner's own items (Duplicate, Mark Blocked…) after the standard ones each time the menu opens.</summary>
    private void OnCardMenuOpening(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (sender is not ContextMenu menu) return;
        foreach (var old in menu.Items.OfType<Control>().Where(c => Equals(c.Tag, ExtraMenuTag)).ToList()) menu.Items.Remove(old);
        if (menu.DataContext is not BoardCardViewModel { HasMenuItems: true } card) return;
        menu.Items.Add(new Separator { Tag = ExtraMenuTag });
        var size = this.TryFindResource("IconSizeSm", out var found) && found is double d ? d : 16;
        foreach (var item in card.MenuItems)
            menu.Items.Add(new MenuItem
            {
                Tag = ExtraMenuTag, Header = item.Header, Command = item.Command, CommandParameter = card,
                InputGesture = item.Gesture is null ? null : KeyGesture.Parse(item.Gesture),
                Icon = new Lucide.Avalonia.LucideIcon { Kind = item.Icon, Size = size },
            });
    }

    private const string ExtraMenuTag = "card-extra";

    /// <summary>Runs the card owner's menu item whose key hint is <paramref name="gesture"/> (Ctrl+D: Duplicate).</summary>
    private static bool RunGesture(BoardCardViewModel card, string gesture)
    {
        if (card.MenuItems.FirstOrDefault(i => i.Gesture == gesture) is not { } item || !item.Command.CanExecute(card)) return false;
        item.Command.Execute(card);
        return true;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsInButton(e.Source) || CardOf(e.Source) is not { } card) return;
        if (e.Key is Key.Enter or Key.Space && e.KeyModifiers == KeyModifiers.None)
        {
            if (card.OpenCommand?.CanExecute(card) == true) card.OpenCommand.Execute(card);
            e.Handled = true;
        }
        else if (e.Key == Key.O && e.KeyModifiers == KeyModifiers.Control && card.WorkspaceCommand is { } workspace)
        {
            if (workspace.CanExecute(card)) workspace.Execute(card);
            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Right && e.KeyModifiers == KeyModifiers.Control && Board is { } board)
        {
            board.MoveSideways(card, e.Key == Key.Left ? -1 : 1);
            e.Handled = true;
        }
        else if (e.Key == Key.D && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = RunGesture(card, "Ctrl+D");
        }
        else if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control && Board is { CanCheck: true } checkBoard)
        {
            checkBoard.ToggleChecked(card, extend: false);
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------ drag

    private void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ClearPress();
        if (Board is not { IsReadOnly: false } || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (IsInButton(e.Source) || CardOf(e.Source) is not { CanMove: true } card) return;
        _press = e;
        _pressAt = e.GetPosition(this);
        _pressCard = card;
        _pressItem = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        _pressInItem = _pressItem is null ? default : e.GetPosition(_pressItem);
    }

    private async void OnCardPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_press is not { } press || _pressCard is not { } card) return;
        if (!DragThreshold.Exceeded(_pressAt, e.GetPosition(this))) return;
        // The card's picture follows the pointer until the drag ends, and the card itself is dimmed.
        var ghost = _pressItem is { } item && TopLevel.GetTopLevel(this) is { } topLevel
            ? BoardDragGhost.Show(item, _pressInItem, e.GetPosition(topLevel))
            : null;
        ClearPress();
        await DragStart.RunAsync(press, BoardCardDrag.Create(card), DragDropEffects.Move, () =>
        {
            ghost?.Dispose();
            Board?.ClearDropTargets();
        });
    }

    private void OnPointerEnded(object? sender, RoutedEventArgs e) => ClearPress();

    private void ClearPress()
    {
        _press = null;
        _pressCard = null;
        _pressItem = null;
    }

    // ------------------------------------------------------------------ drop

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (Board is not { } board || BoardCardDrag.TryGet(e.DataTransfer) is not { } card) return;
        var column = ColumnOf(e.Source);
        foreach (var other in board.AllColumns) other.IsDropTarget = ReferenceEquals(other, column) && board.CanDrop(card, column);
        e.DragEffects = board.CanDrop(card, column) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => Board?.ClearDropTargets();

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (Board is not { } board || BoardCardDrag.TryGet(e.DataTransfer) is not { } card) return;
        board.ClearDropTargets();
        DropAt(card, e.GetPosition(this));
        e.Handled = true;
    }

    /// <summary>
    /// Drops <paramref name="card"/> at a point of the board (in the board's own coordinates): into the column under
    /// the point, before the first of that column's other cards whose middle is below the point, or at the end when
    /// there is none. False when the point is over no column or the board refuses the drop.
    /// </summary>
    public bool DropAt(BoardCardViewModel card, Point point)
    {
        if (Board is not { } board) return false;
        var columnBorder = ColumnBorderOf(this.InputHitTest(point));
        if (columnBorder?.DataContext is not BoardColumnViewModel column) return false;
        return board.Drop(card, column, InsertionIndex(columnBorder, column, card, point));
    }

    /// <summary>
    /// Where a drop at <paramref name="point"/> lands among the column's other shown cards (the dragged card and the cards a
    /// filter hides not counted): the position of the first card whose middle is below the point, or -1 (the end) when no card is.
    /// </summary>
    private int InsertionIndex(Border columnBorder, BoardColumnViewModel column, BoardCardViewModel dragged, Point point)
    {
        var others = column.Cards.Where(c => c.IsShown && !ReferenceEquals(c, dragged)).ToList();
        foreach (var item in columnBorder.GetVisualDescendants().OfType<ListBoxItem>())
        {
            if (item.DataContext is not BoardCardViewModel { IsShown: true } over || ReferenceEquals(over, dragged)) continue;
            if (item.TranslatePoint(new Point(0, item.Bounds.Height / 2), this) is { } middle && middle.Y > point.Y)
                return others.IndexOf(over);
        }

        return -1;
    }
}
