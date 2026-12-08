using System;
using System.Collections.Generic;

namespace Olympus_2.Services.Maps;

/// <summary>
/// What part of the world the Site Map shows: a centre in degrees and a whole zoom level, with panning by screen pixels,
/// zooming that keeps the point under the pointer still, fitting a set of points, and the screen position of a place in a
/// view of a given size. <see cref="Changed"/> fires after every change so the map redraws. Pure (no UI).
/// </summary>
public sealed class MapViewport
{
    public MapViewport(double latitude = 39.5, double longitude = -98.35, int zoom = 4)
    {
        Latitude = Math.Clamp(latitude, -WebMercator.MaxLatitude, WebMercator.MaxLatitude);
        Longitude = Wrap(longitude);
        Zoom = WebMercator.ClampZoom(zoom);
    }

    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public int Zoom { get; private set; }

    public bool CanZoomIn => Zoom < WebMercator.MaxZoom;
    public bool CanZoomOut => Zoom > WebMercator.MinZoom;

    public event Action? Changed;

    /// <summary>The centre in world pixels at the current zoom.</summary>
    public MapPoint Centre => WebMercator.ToPixel(Latitude, Longitude, Zoom);

    /// <summary>Where a place is drawn in a view of <paramref name="width"/> × <paramref name="height"/> pixels.</summary>
    public (double X, double Y) ScreenOf(double latitude, double longitude, double width, double height)
    {
        var p = WebMercator.ToPixel(latitude, longitude, Zoom);
        var c = Centre;
        // The copy of the place nearest the centre, so a pin near the date line is drawn on the side the view shows.
        var world = WebMercator.WorldSize(Zoom);
        var dx = p.X - c.X;
        if (dx > world / 2) dx -= world;
        else if (dx < -world / 2) dx += world;
        return (width / 2 + dx, height / 2 + (p.Y - c.Y));
    }

    /// <summary>Moves the map with the pointer: a drag of (dx, dy) pixels moves the world by that much.</summary>
    public void PanBy(double dx, double dy)
    {
        if (dx == 0 && dy == 0) return;
        var c = Centre;
        SetCentre(new MapPoint(c.X - dx, c.Y - dy), Zoom);
        Changed?.Invoke();
    }

    /// <summary>
    /// One zoom level in (<paramref name="steps"/> &gt; 0) or out, keeping the place under screen point (x, y) of a view of
    /// <paramref name="width"/> × <paramref name="height"/> where it is. False when already at the limit.
    /// </summary>
    public bool ZoomAt(int steps, double x, double y, double width, double height)
    {
        var zoom = WebMercator.ClampZoom(Zoom + steps);
        if (zoom == Zoom) return false;
        var c = Centre;
        var anchor = new MapPoint(c.X + (x - width / 2), c.Y + (y - height / 2));
        var scale = Math.Pow(2, zoom - Zoom);
        var newAnchor = new MapPoint(anchor.X * scale, anchor.Y * scale);
        SetCentre(new MapPoint(newAnchor.X - (x - width / 2), newAnchor.Y - (y - height / 2)), zoom);
        Changed?.Invoke();
        return true;
    }

    /// <summary>One zoom level in or out about the middle of the view.</summary>
    public bool ZoomBy(int steps) => ZoomAt(steps, 0, 0, 0, 0);

    /// <summary>Shows every point (<see cref="WebMercator.Fit"/>) in a view of the given size.</summary>
    public void Fit(IReadOnlyCollection<(double Latitude, double Longitude)> points, double width, double height)
    {
        var (zoom, lat, lon) = WebMercator.Fit(points, width, height);
        Zoom = zoom;
        Latitude = Math.Clamp(lat, -WebMercator.MaxLatitude, WebMercator.MaxLatitude);
        Longitude = Wrap(lon);
        Changed?.Invoke();
    }

    private void SetCentre(MapPoint pixel, int zoom)
    {
        var size = WebMercator.WorldSize(zoom);
        var y = Math.Clamp(pixel.Y, 0, size);
        var (lat, lon) = WebMercator.ToLatLon(new MapPoint(pixel.X, y), zoom);
        Zoom = zoom;
        Latitude = Math.Clamp(lat, -WebMercator.MaxLatitude, WebMercator.MaxLatitude);
        Longitude = Wrap(lon);
    }

    /// <summary>A longitude brought into -180…180.</summary>
    public static double Wrap(double longitude)
    {
        var l = (longitude + 180) % 360;
        if (l < 0) l += 360;
        return l - 180;
    }
}
