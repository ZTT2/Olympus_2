using System;
using Avalonia;
using Avalonia.Controls;
using Olympus_2.Services;
using Olympus_2.Services.Maps;

namespace Olympus_2.Controls;

/// <summary>
/// The map's moving zoom. The wheel, the keys and the zoom buttons add to a distance still to go, which shrinks a little every
/// frame about one screen point (<see cref="ZoomSmoothly"/>); a count mark's click flies to its sites (<see cref="FlyTo"/>). With
/// reduced motion (<see cref="Motion.IsReduced"/>) both go there at once.
/// </summary>
public sealed partial class SiteMapCanvas
{
    /// <summary>How fast the distance to go shrinks: after this time about a third is left.</summary>
    private static readonly TimeSpan GlideTime = TimeSpan.FromMilliseconds(70);

    private static readonly TimeSpan FlightTime = TimeSpan.FromMilliseconds(280);

    private double _zoomToGo;
    private Point _zoomAbout;
    private (MapPosition From, MapPosition To, TimeSpan? Start)? _flight;
    private TimeSpan? _lastFrame;

    /// <summary>When the frame under way was asked for (<see cref="Environment.TickCount64"/>); null while none is.</summary>
    private long? _frameAsked;

    /// <summary>Counts the frames asked for, so one that was given up does nothing when it comes after all.</summary>
    private int _frameNumber;

    /// <summary>A frame that has not come after this many milliseconds never will (its window was hidden or closed): another is asked for.</summary>
    private const long FrameLost = 1000;

    /// <summary>Zooms by a number of levels (a fraction too) about a screen point; more calls while it moves add up.</summary>
    public void ZoomSmoothly(double steps, Point about)
    {
        if (Viewport is not { } viewport || steps == 0) return;
        _flight = null;
        // No distance past the limits is kept: the way back starts at once.
        _zoomToGo = WebMercator.ClampZoom(viewport.Zoom + _zoomToGo + steps) - viewport.Zoom;
        _zoomAbout = about;
        if (Motion.IsReduced || TopLevel.GetTopLevel(this) is null) Glide(1);
        else AskForFrame();
    }

    /// <summary>Goes to a position in one even movement.</summary>
    public void FlyTo(MapPosition to)
    {
        if (Viewport is not { } viewport) return;
        StopMoving();
        if (Motion.IsReduced || TopLevel.GetTopLevel(this) is null)
        {
            viewport.Show(to);
            return;
        }
        _flight = (viewport.Position, to, null);
        AskForFrame();
    }

    private void StopMoving()
    {
        _zoomToGo = 0;
        _flight = null;
    }

    private void AskForFrame()
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        if (_frameAsked is { } asked && Environment.TickCount64 - asked < FrameLost) return;
        _frameAsked = Environment.TickCount64;
        var number = ++_frameNumber;
        top.RequestAnimationFrame(now =>
        {
            if (number == _frameNumber) OnFrame(now);
        });
    }

    /// <summary>The map left its window: a frame asked for there may never come, and must not stop the next one.</summary>
    private void ForgetFrame()
    {
        _frameNumber++;
        (_frameAsked, _lastFrame) = (null, null);
    }

    private void OnFrame(TimeSpan now)
    {
        _frameAsked = null;
        // The first frame of a movement has no frame before it: it counts as one at 60 a second.
        var passed = _lastFrame is { } last && now > last ? now - last : TimeSpan.FromMilliseconds(16);
        _lastFrame = now;
        if (_flight is { } flight) Fly(flight, now);
        else if (_zoomToGo != 0) Glide(1 - Math.Exp(-(passed / GlideTime)));
        if (_flight is not null || _zoomToGo != 0) AskForFrame();
        else _lastFrame = null;
    }

    /// <summary>Takes a part (0 to 1) of the distance to go; the last bit goes in one.</summary>
    private void Glide(double part)
    {
        if (Viewport is not { } viewport) return;
        var isLast = part >= 1 || Math.Abs(_zoomToGo) < 0.004;
        var step = isLast ? _zoomToGo : _zoomToGo * part;
        _zoomToGo = isLast ? 0 : _zoomToGo - step;
        viewport.ZoomAt(step, _zoomAbout.X, _zoomAbout.Y, Bounds.Width, Bounds.Height);
    }

    private void Fly((MapPosition From, MapPosition To, TimeSpan? Start) flight, TimeSpan now)
    {
        var start = flight.Start ?? now;
        var t = Math.Clamp((now - start) / FlightTime, 0, 1);
        _flight = t >= 1 ? null : flight with { Start = start };
        Viewport?.Show(MapViewport.Between(flight.From, flight.To, 1 - Math.Pow(1 - t, 3)));
    }
}
