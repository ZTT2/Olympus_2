using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Olympus_2.Models;
using Olympus_2.Services.Maps;

namespace Olympus_2.Controls;

/// <summary>
/// Pointer and keys on the map. Drag pans, the wheel zooms about the pointer, a double click zooms in, a click on a pin runs
/// <see cref="PinCommand"/>, a click on a count mark zooms to its sites or spreads them out. Arrows pan, + and − zoom, N and P step
/// through the pins and count marks in view (next, previous), Enter is a click on that one and the menu key opens its menu. In
/// placing mode a click sets the marker, a drag on the marker moves it, and the pins don't answer.
/// </summary>
public sealed partial class SiteMapCanvas
{
    /// <summary>Levels for one notch of a mouse wheel (a touchpad sends many small parts of one).</summary>
    internal const double StepsPerNotch = 0.6;

    private const double DragThreshold = 4;
    private const double KeyPan = 64;

    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);
    private static readonly Cursor CrossCursor = new(StandardCursorType.Cross);
    private static readonly Cursor MoveCursor = new(StandardCursorType.SizeAll);

    private Point? _pressedAt;
    private Point _lastDrag;
    private bool _dragging;

    /// <summary>From the pointer to the marker's tip while the marker is dragged; null while it is not.</summary>
    private Point? _markerGrip;

    /// <summary>The last click did something (a pin, a count mark): a second click soon after is not a double click on the map.</summary>
    private bool _clickTaken;

    private Shown? _hovered;

    /// <summary>The pin or count mark the keys are on.</summary>
    private Shown? _current;

    private bool _showsFocus;

    /// <summary>What is under a screen point (the topmost, drawn last), or null.</summary>
    internal Shown? At(Point point) => ShownNow().LastOrDefault(s => Distance(s.Centre, point) <= s.Radius + 3);

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private bool IsOnMarker(Point point)
    {
        if (!IsPlacing || Marker is not { } marker || Viewport is not { } viewport) return false;
        var tip = MarkerTip(viewport, marker);
        return Math.Abs(point.X - tip.X) <= MarkerHead + 3 && point.Y <= tip.Y + 4 && point.Y >= tip.Y - MarkerHeight - 4;
    }

    private void SetMarker(Point tip)
    {
        if (Viewport is not { } viewport) return;
        var place = viewport.PlaceAt(tip.X, tip.Y, Bounds.Width, Bounds.Height);
        SetCurrentValue(MarkerProperty, new GeoPoint(SiteLocation.Rounded(place.Latitude), SiteLocation.Rounded(place.Longitude)));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var point = e.GetPosition(this);
        Focus();
        e.Handled = true;
        StopMoving();
        if (e.ClickCount == 2 && !_clickTaken)
        {
            _pressedAt = null;
            ZoomSmoothly(1, point);
            return;
        }

        _pressedAt = _lastDrag = point;
        _dragging = false;
        _markerGrip = null;
        if (IsOnMarker(point)) _markerGrip = MarkerTip(Viewport!, Marker!.Value) - point;
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (_pressedAt is { } start)
        {
            if (!_dragging && Distance(point, start) < DragThreshold) return;
            _dragging = true;
            if (_markerGrip is { } grip) SetMarker(point + grip);
            else Viewport?.PanBy(point.X - _lastDrag.X, point.Y - _lastDrag.Y);
            _lastDrag = point;
            return;
        }

        if (IsPlacing) Cursor = IsOnMarker(point) ? MoveCursor : CrossCursor;
        else SetHovered(At(point));
    }

    private void SetHovered(Shown? shown)
    {
        if (shown is null ? _hovered is null : shown.IsSameAs(_hovered)) return;
        _hovered = shown;
        ToolTip.SetTip(this, shown is null ? null : TooltipOf(shown));
        ToolTip.SetIsOpen(this, shown is not null);
        if (!IsPlacing) Cursor = shown is null ? Cursor.Default : HandCursor;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressedAt is null) return;
        var (dragged, onMarker) = (_dragging, _markerGrip is not null);
        EndPress();
        e.Pointer.Capture(null);
        _clickTaken = false;
        if (dragged) return;
        var point = e.GetPosition(this);
        if (IsPlacing)
        {
            if (!onMarker) SetMarker(point);
        }
        else if (At(point) is { } shown)
        {
            _clickTaken = true;
            Click(shown);
        }
        else if (_spread is not null)
        {
            _spread = null;
            InvalidateVisual();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndPress();
    }

    private void EndPress()
    {
        _pressedAt = null;
        _dragging = false;
        _markerGrip = null;
    }

    /// <summary>A pin runs its command; a count mark flies to its sites, or spreads them out when they are at one place.</summary>
    private void Click(Shown shown)
    {
        SetHovered(null);
        if (shown.Pin is { } pin)
        {
            if (PinCommand is { } command && command.CanExecute(pin)) command.Execute(pin);
            return;
        }

        if (_marks is not { } marks || Viewport is not { } viewport) return;
        if (marks.IsSamePlace(shown.Mark))
        {
            (_spread, _current) = (shown.Mark, null);
            InvalidateVisual();
            return;
        }

        var sites = shown.Mark.Pins.Select(p => (p.Latitude, p.Longitude)).ToList();
        if (viewport.PositionFor(sites, SiteMarkIndex.SamePlaceZoom) is not { } position) return;
        // At least as near as it takes for the sites to come apart, however small the map is.
        FlyTo(position with { Zoom = Math.Max(position.Zoom, marks.SplitZoom(shown.Mark) ?? 0) });
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHovered(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        ZoomByWheel(e);
    }

    /// <summary>Zooms with a turn of the wheel about the pointer. The turn is always used up here, so nothing around the map scrolls.</summary>
    internal void ZoomByWheel(PointerWheelEventArgs e)
    {
        e.Handled = true;
        ZoomSmoothly(Math.Clamp(e.Delta.Y, -3, 3) * StepsPerNotch, e.GetPosition(this));
    }

    private Point Middle => new(Bounds.Width / 2, Bounds.Height / 2);

    public void ZoomIn() => ZoomSmoothly(1, Middle);

    public void ZoomOut() => ZoomSmoothly(-1, Middle);

    /// <summary>Fit All Sites: every pin shown on the map, in view.</summary>
    public void FitAll()
    {
        StopMoving();
        Viewport?.FitPoints((Pins ?? []).Select(p => (p.Latitude, p.Longitude)));
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _showsFocus = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _showsFocus = false;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Viewport is not { } viewport || (e.KeyModifiers & ~KeyModifiers.Shift) != 0) return;
        switch (e.Key)
        {
            case Key.Left: viewport.PanBy(KeyPan, 0); break;
            case Key.Right: viewport.PanBy(-KeyPan, 0); break;
            case Key.Up: viewport.PanBy(0, KeyPan); break;
            case Key.Down: viewport.PanBy(0, -KeyPan); break;
            case Key.OemPlus or Key.Add: ZoomIn(); break;
            case Key.OemMinus or Key.Subtract: ZoomOut(); break;
            case Key.N when !IsPlacing: Step(1); break;
            case Key.P when !IsPlacing: Step(-1); break;
            case Key.Enter or Key.Space when !IsPlacing && _current is not null: Click(_current); break;
            case Key.Escape when _spread is not null:
                (_spread, _current) = (null, null);
                InvalidateVisual();
                break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>Puts the keys on the next pin or count mark in view, from left to right (while a mark is spread out: on its sites).</summary>
    private void Step(int by)
    {
        var shown = ShownNow().Where(s => _spread is null || ReferenceEquals(s.Mark, _spread))
            .OrderBy(s => s.Centre.X).ThenBy(s => s.Centre.Y).ToList();
        if (shown.Count == 0) return;
        var at = shown.FindIndex(s => s.IsSameAs(_current));
        var current = shown[at < 0 ? (by > 0 ? 0 : shown.Count - 1) : (at + by + shown.Count) % shown.Count];
        SetHovered(current);   // its tooltip says what it is
        _current = current;
        InvalidateVisual();
    }

    /// <summary>The menu of the pin under the pointer, or of the one the keys are on.</summary>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        if (IsPlacing) return;
        var shown = e.TryGetPosition(this, out var point) ? At(point) : _current;
        if (shown?.Pin is not { } pin || MenuFor(pin) is not { } menu) return;
        SetHovered(null);
        menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
        menu.HorizontalOffset = shown.Centre.X;
        menu.VerticalOffset = shown.Centre.Y + shown.Radius - Bounds.Height;
        menu.ShowAt(this);
    }

    /// <summary>A pin's menu: its click, and Move Pin for an account that may edit the site.</summary>
    internal MenuFlyout? MenuFor(SiteMapPin pin)
    {
        var menu = new MenuFlyout();
        if (PinCommand is { } open && open.CanExecute(pin))
            menu.Items.Add(new MenuItem { Header = PinCommandText, Command = open, CommandParameter = pin });
        if (MovePinCommand is { } move && move.CanExecute(pin))
            menu.Items.Add(new MenuItem { Header = "Move Pin", Command = move, CommandParameter = pin });
        return menu.Items.Count > 0 ? menu : null;
    }
}
