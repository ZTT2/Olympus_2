using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels.Boards;

namespace Olympus_2.Views.Boards;

/// <summary>
/// The Timeline tab's pointer and key work (BRD.14): drag a bar to move its task by whole days, drag its right end (the grip) to change
/// its last day; the bar follows the pointer and snaps when released (<see cref="BoardsViewModel.ShiftTimelineBar"/>). Double-click or
/// Enter opens the task; Left/Right move a focused bar a day, Shift+Left/Right change its last day.
/// </summary>
public partial class BoardTimelineView : UserControl
{
    private const string BarClass = "TimelineTask";
    private const string GripClass = "TimelineGrip";

    private TimelineBarRow? _dragBar;
    private Point _dragFrom;
    private double _dragLeft, _dragWidth;
    private bool _stretching, _moved;

    public BoardTimelineView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, _) => Cancel(), RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
    }

    private BoardsViewModel? Page => DataContext as BoardsViewModel;

    private static Border? BarOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(BarClass));

    private static bool IsGrip(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains(GripClass)) == true;

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (BarOf(e.Source) is not { DataContext: TimelineBarRow bar } border) return;
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed) return;
        border.Focus();
        if (e.ClickCount == 2)
        {
            Page?.OpenTimelineBarCommand.Execute(bar);
            e.Handled = true;
            return;
        }

        if (!bar.CanChange) return;
        _dragBar = bar;
        _dragFrom = point.Position;
        _dragLeft = bar.Left;
        _dragWidth = bar.Width;
        _stretching = IsGrip(e.Source);
        _moved = false;
        e.Pointer.Capture(border);
        e.Handled = true;
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_dragBar is not { } bar) return;
        var dx = e.GetPosition(this).X - _dragFrom.X;
        if (!_moved && Math.Abs(dx) < BoardsViewModel.TimelineDayWidth / 4) return;
        _moved = true;
        if (_stretching) bar.Width = Math.Max(BoardsViewModel.TimelineDayWidth, _dragWidth + dx);
        else bar.Left = _dragLeft + dx;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragBar is not { } bar) return;
        var dx = e.GetPosition(this).X - _dragFrom.X;
        var days = _moved ? (int)Math.Round(dx / BoardsViewModel.TimelineDayWidth) : 0;
        var stretching = _stretching;
        Cancel();
        e.Pointer.Capture(null);
        if (days != 0) Page?.ShiftTimelineBar(bar, stretching ? 0 : days, stretching ? days : 0);
    }

    /// <summary>Puts a dragged bar back where it was (also before a save: the reload places it).</summary>
    private void Cancel()
    {
        if (_dragBar is { } bar)
        {
            bar.Left = _dragLeft;
            bar.Width = _dragWidth;
        }

        _dragBar = null;
        _moved = false;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (Page is not { } page || BarOf(e.Source) is not { DataContext: TimelineBarRow bar }) return;
        var stretch = e.KeyModifiers == KeyModifiers.Shift;
        if (e.KeyModifiers != KeyModifiers.None && !stretch) return;
        switch (e.Key)
        {
            case Key.Enter when !stretch:
                page.OpenTimelineBarCommand.Execute(bar);
                break;
            case Key.Left:
                page.ShiftTimelineBar(bar, stretch ? 0 : -1, stretch ? -1 : 0);
                break;
            case Key.Right:
                page.ShiftTimelineBar(bar, stretch ? 0 : 1, stretch ? 1 : 0);
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}
