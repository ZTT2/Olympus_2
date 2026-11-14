using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Olympus_2.Controls;

/// <summary>
/// Panning a scroll viewer by holding the middle mouse button (the wheel button) and dragging: the content follows the
/// pointer, as far as the scroll viewer can scroll. Used by the document viewer and the report preview, where a zoomed
/// page is larger than its area.
/// </summary>
public static class MiddleDragPan
{
    /// <summary>Makes <paramref name="scroll"/> pan while the middle mouse button is held and the pointer moves.</summary>
    public static void Attach(ScrollViewer scroll)
    {
        Point? last = null;

        void Stop(IPointer? pointer)
        {
            if (last is null) return;
            last = null;
            scroll.Cursor = null;
            if (ReferenceEquals(pointer?.Captured, scroll)) pointer.Capture(null);
        }

        // Tunnel: the page inside would otherwise see the press first.
        scroll.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(scroll).Properties.IsMiddleButtonPressed) return;
            last = e.GetPosition(scroll);
            e.Pointer.Capture(scroll);
            scroll.Cursor = new Cursor(StandardCursorType.SizeAll);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

        scroll.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            if (last is not { } from) return;
            if (!e.GetCurrentPoint(scroll).Properties.IsMiddleButtonPressed)
            {
                Stop(e.Pointer);   // the button came up somewhere the release was not seen
                return;
            }
            var now = e.GetPosition(scroll);
            scroll.Offset = Pan(scroll.Offset, now - from, scroll.Extent, scroll.Viewport);
            last = now;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

        scroll.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (last is null || e.InitialPressMouseButton != MouseButton.Middle) return;
            Stop(e.Pointer);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

        scroll.PointerCaptureLost += (_, e) => Stop(e.Pointer);
    }

    /// <summary>
    /// The scroll offset after the pointer dragged the content by <paramref name="drag"/>: the content moves with the pointer,
    /// so the offset moves the other way, and stays inside what can be scrolled.
    /// </summary>
    internal static Vector Pan(Vector offset, Vector drag, Size extent, Size viewport) => new(
        Math.Clamp(offset.X - drag.X, 0, Math.Max(0, extent.Width - viewport.Width)),
        Math.Clamp(offset.Y - drag.Y, 0, Math.Max(0, extent.Height - viewport.Height)));
}
