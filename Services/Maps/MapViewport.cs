using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services.Maps;

/// <summary>Where the map looks: the centre in degrees and the zoom.</summary>
public readonly record struct MapPosition(double Latitude, double Longitude, double Zoom);

/// <summary>
/// What part of the world the Site Map shows: a centre in degrees and a zoom with fractions, with panning by screen pixels,
/// zooming that keeps the point under the pointer still, fitting a set of points, and the screen position of a place in a
/// view of a given size. The map control tells it its size (<see cref="SetSize"/>); a fit asked for earlier is made then, and
/// made again when the size changes, until the user pans or zooms. <see cref="Changed"/> fires after every change so the map
/// redraws. Pure (no UI).
/// </summary>
public sealed class MapViewport
{
    private IReadOnlyList<(double Latitude, double Longitude)>? _fit;
    private double _maxFitZoom = WebMercator.MaxFitZoom;

    public MapViewport(double latitude = 39.5, double longitude = -98.35, double zoom = 4)
    {
        Latitude = Math.Clamp(latitude, -WebMercator.MaxLatitude, WebMercator.MaxLatitude);
        Longitude = Wrap(longitude);
        Zoom = WebMercator.ClampZoom(zoom);
    }

    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public double Zoom { get; private set; }

    /// <summary>The map's size in pixels; 0 until the map control is laid out.</summary>
    public double Width { get; private set; }
    public double Height { get; private set; }

    public MapPosition Position => new(Latitude, Longitude, Zoom);

    public bool CanZoomIn => Zoom < WebMercator.MaxZoom;
    public bool CanZoomOut => Zoom > WebMercator.MinZoom;

    /// <summary>The view is the one <see cref="FitPoints"/> made: no pan or zoom since.</summary>
    public bool IsFitted => _fit is not null;

    public event Action? Changed;

    /// <summary>The centre in world pixels at the current zoom.</summary>
    public MapPoint Centre => WebMercator.ToPixel(Latitude, Longitude, Zoom);

    /// <summary>Where a place is drawn in a view of <paramref name="width"/> × <paramref name="height"/> pixels.</summary>
    public (double X, double Y) ScreenOf(double latitude, double longitude, double width, double height) =>
        ScreenOf(WebMercator.ToPixel(latitude, longitude, 0), width, height);

    /// <summary>Where a point in world pixels at zoom 0 is drawn.</summary>
    public (double X, double Y) ScreenOf(MapPoint world, double width, double height)
    {
        var scale = Math.Pow(2, Zoom);
        var c = Centre;
        // The copy of the place nearest the centre, so a pin near the date line is drawn on the side the view shows.
        var size = WebMercator.WorldSize(Zoom);
        var dx = world.X * scale - c.X;
        if (dx > size / 2) dx -= size;
        else if (dx < -size / 2) dx += size;
        return (width / 2 + dx, height / 2 + (world.Y * scale - c.Y));
    }

    /// <summary>The place at a screen point; its longitude is in -180…180 also where the map shows the world a second time.</summary>
    public GeoPoint PlaceAt(double x, double y, double width, double height)
    {
        var c = Centre;
        var row = Math.Clamp(c.Y + (y - height / 2), 0, WebMercator.WorldSize(Zoom));
        var (lat, lon) = WebMercator.ToLatLon(new MapPoint(c.X + (x - width / 2), row), Zoom);
        return new GeoPoint(lat, Wrap(lon));
    }

    /// <summary>The map control's size. The first size makes the fit that was asked for; a later one makes it again while the user has not moved the map.</summary>
    public void SetSize(double width, double height)
    {
        if (width <= 0 || height <= 0 || (width == Width && height == Height)) return;
        (Width, Height) = (width, height);
        if (_fit is not null) ApplyFit();
    }

    /// <summary>Moves the map with the pointer: a drag of (dx, dy) pixels moves the world by that much.</summary>
    public void PanBy(double dx, double dy)
    {
        if (dx == 0 && dy == 0) return;
        _fit = null;
        var c = Centre;
        SetCentre(new MapPoint(c.X - dx, c.Y - dy), Zoom);
        Changed?.Invoke();
    }

    /// <summary>
    /// Zooms by <paramref name="steps"/> levels (a fraction is a part of a level; below 0 is out), keeping the place under
    /// screen point (x, y) of a view of <paramref name="width"/> × <paramref name="height"/> where it is. False when already at
    /// the limit.
    /// </summary>
    public bool ZoomAt(double steps, double x, double y, double width, double height)
    {
        var zoom = WebMercator.ClampZoom(Zoom + steps);
        if (zoom == Zoom) return false;
        _fit = null;
        var c = Centre;
        var scale = Math.Pow(2, zoom - Zoom);
        var (fromCentreX, fromCentreY) = (x - width / 2, y - height / 2);
        SetCentre(new MapPoint((c.X + fromCentreX) * scale - fromCentreX, (c.Y + fromCentreY) * scale - fromCentreY), zoom);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Zooms about the middle of the view.</summary>
    public bool ZoomBy(double steps) => ZoomAt(steps, 0, 0, 0, 0);

    /// <summary>Goes to a position at once.</summary>
    public void Show(MapPosition position)
    {
        _fit = null;
        Take(position);
    }

    /// <summary>The position that shows every point, at most at <paramref name="maxZoom"/>; null while the map has no size.</summary>
    public MapPosition? PositionFor(IReadOnlyCollection<(double Latitude, double Longitude)> points, double maxZoom)
    {
        if (Width <= 0 || Height <= 0) return null;
        var (zoom, lat, lon) = WebMercator.Fit(points, Width, Height, maxZoom: maxZoom);
        return new MapPosition(lat, lon, zoom);
    }

    /// <summary>Shows every point (<see cref="WebMercator.Fit"/>), now or as soon as the map has a size.</summary>
    public void FitPoints(IEnumerable<(double Latitude, double Longitude)> points, double maxZoom = WebMercator.MaxFitZoom)
    {
        (_fit, _maxFitZoom) = (points.ToList(), maxZoom);
        if (Width > 0 && Height > 0) ApplyFit();
    }

    private void ApplyFit()
    {
        if (_fit is { } points && PositionFor(points, _maxFitZoom) is { } position) Take(position);
    }

    /// <summary>
    /// The position a part <paramref name="t"/> (0 to 1) of the way between two: the zoom goes evenly and the centre so that one
    /// point of the screen stays still, which is what a zoom about that point looks like.
    /// </summary>
    public static MapPosition Between(MapPosition from, MapPosition to, double t)
    {
        if (t <= 0) return from;
        if (t >= 1) return to;
        var zoom = from.Zoom + (to.Zoom - from.Zoom) * t;
        var (s0, s1) = (Math.Pow(2, -from.Zoom), Math.Pow(2, -to.Zoom));
        var part = Math.Abs(s1 - s0) < 1e-12 ? t : (Math.Pow(2, -zoom) - s0) / (s1 - s0);
        var a = WebMercator.ToPixel(from.Latitude, from.Longitude, 0);
        var b = WebMercator.ToPixel(to.Latitude, to.Longitude, 0);
        var dx = b.X - a.X;   // the short way round the world
        if (dx > WebMercator.TileSize / 2d) dx -= WebMercator.TileSize;
        else if (dx < -WebMercator.TileSize / 2d) dx += WebMercator.TileSize;
        var (lat, lon) = WebMercator.ToLatLon(new MapPoint(a.X + dx * part, a.Y + (b.Y - a.Y) * part), 0);
        return new MapPosition(lat, Wrap(lon), zoom);
    }

    private void Take(MapPosition position)
    {
        Zoom = WebMercator.ClampZoom(position.Zoom);
        Latitude = Math.Clamp(position.Latitude, -WebMercator.MaxLatitude, WebMercator.MaxLatitude);
        Longitude = Wrap(position.Longitude);
        Changed?.Invoke();
    }

    private void SetCentre(MapPoint pixel, double zoom)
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
