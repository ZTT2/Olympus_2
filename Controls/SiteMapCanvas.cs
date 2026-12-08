using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Maps;

namespace Olympus_2.Controls;

/// <summary>
/// The Site Map's map (glossary: Site Map): OpenStreetMap tiles from <see cref="TileSource"/> under a pin per site,
/// coloured by its tone (the theme's error, warning, success or muted colour). Drag pans, the wheel zooms about the
/// pointer, a click on a pin runs <see cref="PinCommand"/> with the <see cref="SiteMapPin"/>, hovering shows its tooltip.
/// Only the tiles in view are asked for (no prefetch); where a tile is missing a plain grid is drawn, and while the tile
/// source is offline the map says "Map tiles unavailable offline". The OpenStreetMap attribution is always shown.
/// </summary>
public sealed class SiteMapCanvas : Control
{
    /// <summary>Shown over the map while tiles can't be downloaded.</summary>
    public const string OfflineText = "Map tiles unavailable offline";

    private const double PinRadius = 7;
    private const double DragThreshold = 4;
    private const int MaxCachedTiles = 160;

    public static readonly StyledProperty<MapViewport?> ViewportProperty =
        AvaloniaProperty.Register<SiteMapCanvas, MapViewport?>(nameof(Viewport));

    public static readonly StyledProperty<IReadOnlyList<SiteMapPin>?> PinsProperty =
        AvaloniaProperty.Register<SiteMapCanvas, IReadOnlyList<SiteMapPin>?>(nameof(Pins));

    public static readonly StyledProperty<IMapTileSource?> TileSourceProperty =
        AvaloniaProperty.Register<SiteMapCanvas, IMapTileSource?>(nameof(TileSource));

    public static readonly StyledProperty<ICommand?> PinCommandProperty =
        AvaloniaProperty.Register<SiteMapCanvas, ICommand?>(nameof(PinCommand));

    private readonly Dictionary<TileId, Bitmap> _tiles = new();
    private readonly HashSet<TileId> _pending = new();
    private readonly HashSet<TileId> _failed = new();
    private CancellationTokenSource _loads = new();
    private Point? _pressedAt;
    private Point _lastDrag;
    private bool _dragging;
    private SiteMapPin? _hovered;

    static SiteMapCanvas() => AffectsRender<SiteMapCanvas>(ViewportProperty, PinsProperty, TileSourceProperty);

    public SiteMapCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public MapViewport? Viewport
    {
        get => GetValue(ViewportProperty);
        set => SetValue(ViewportProperty, value);
    }

    public IReadOnlyList<SiteMapPin>? Pins
    {
        get => GetValue(PinsProperty);
        set => SetValue(PinsProperty, value);
    }

    public IMapTileSource? TileSource
    {
        get => GetValue(TileSourceProperty);
        set => SetValue(TileSourceProperty, value);
    }

    /// <summary>Run with the clicked <see cref="SiteMapPin"/>.</summary>
    public ICommand? PinCommand
    {
        get => GetValue(PinCommandProperty);
        set => SetValue(PinCommandProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ViewportProperty)
        {
            if (change.OldValue is MapViewport old) old.Changed -= OnViewportChanged;
            if (change.NewValue is MapViewport viewport && VisualRoot is not null) viewport.Changed += OnViewportChanged;
        }
        else if (change.Property == TileSourceProperty)
        {
            ForgetTiles();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Viewport is { } viewport) viewport.Changed += OnViewportChanged;
        ThemeService.Changed += InvalidateVisual;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (Viewport is { } viewport) viewport.Changed -= OnViewportChanged;
        ThemeService.Changed -= InvalidateVisual;
        ForgetTiles();
    }

    private void OnViewportChanged()
    {
        _failed.Clear();   // a tile that failed may be had now (the source itself waits before asking again)
        InvalidateVisual();
    }

    /// <summary>Stops the downloads under way and drops the tiles in memory (the disk cache keeps them).</summary>
    private void ForgetTiles()
    {
        _loads.Cancel();
        _loads.Dispose();
        _loads = new CancellationTokenSource();
        _pending.Clear();
        _failed.Clear();
        _tiles.Clear();   // not disposed: a frame being composed may still draw one; the GC frees them
    }

    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;

    private double Size(string key, double fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is double d && d > 0 ? d : fallback;

    private IBrush ToneBrush(PinTone tone) => Brush(tone switch
    {
        PinTone.Error => "ErrorColor",
        PinTone.Warning => "WarningColor",
        PinTone.Success => "SuccessColor",
        _ => "MutedForegroundColor"
    });

    private FormattedText Text(string text, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default), Size("FontSizeCaption", 12), brush);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (Viewport is not { } viewport || width < 1 || height < 1) return;

        var grid = new Pen(Brush("BorderColor"), 1);
        context.DrawRectangle(Brush("MutedColor"), null, new Rect(0, 0, width, height));

        var visible = WebMercator.VisibleTiles(viewport.Centre, viewport.Zoom, width, height).ToList();
        var missing = 0;
        foreach (var (tile, left, top) in visible)
        {
            var rect = new Rect(left, top, WebMercator.TileSize, WebMercator.TileSize);
            if (_tiles.TryGetValue(tile, out var bitmap))
            {
                context.DrawImage(bitmap, rect);
                continue;
            }
            missing++;
            context.DrawRectangle(null, grid, rect);
            Request(tile);
        }

        foreach (var pin in Pins ?? Array.Empty<SiteMapPin>())
        {
            var (x, y) = viewport.ScreenOf(pin.Latitude, pin.Longitude, width, height);
            if (x < -PinRadius || y < -PinRadius || x > width + PinRadius || y > height + PinRadius) continue;
            var radius = ReferenceEquals(pin, _hovered) ? PinRadius + 2 : PinRadius;
            context.DrawEllipse(ToneBrush(pin.Tone), new Pen(Brush("BackgroundColor"), 2), new Point(x, y), radius, radius);
        }

        var background = Brush("BackgroundColor");
        var attribution = Text(OsmHttp.Attribution, Brush("MutedForegroundColor"));
        var box = new Rect(width - attribution.Width - 8, height - attribution.Height - 4, attribution.Width + 8, attribution.Height + 4);
        context.DrawRectangle(background, null, box);
        context.DrawText(attribution, new Point(box.X + 4, box.Y + 2));

        if (missing > 0 && TileSource is not { IsOffline: false })
        {
            var offline = Text(OfflineText, Brush("ForegroundColor"));
            var note = new Rect((width - offline.Width) / 2 - 8, 8, offline.Width + 16, offline.Height + 8);
            context.DrawRectangle(background, grid, note);
            context.DrawText(offline, new Point(note.X + 8, note.Y + 4));
        }
    }

    /// <summary>Asks the tile source for one tile in view (once; a failed tile waits until the view changes).</summary>
    private void Request(TileId tile)
    {
        if (TileSource is not { } source || _pending.Contains(tile) || _failed.Contains(tile)) return;
        _pending.Add(tile);
        var token = _loads.Token;
        _ = LoadAsync(source, tile, token);
    }

    private async Task LoadAsync(IMapTileSource source, TileId tile, CancellationToken token)
    {
        Bitmap? bitmap = null;
        try
        {
            var bytes = await source.GetAsync(tile, token).ConfigureAwait(false);
            if (bytes is { Length: > 0 }) bitmap = Decode(bytes);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (token.IsCancellationRequested) return;
            _pending.Remove(tile);
            if (bitmap is null)
            {
                _failed.Add(tile);
            }
            else
            {
                if (_tiles.Count >= MaxCachedTiles) _tiles.Clear();
                _tiles[tile] = bitmap;
            }
            InvalidateVisual();
        });
    }

    /// <summary>A tile's PNG as a bitmap; null when the bytes are not a picture (a server error page).</summary>
    private static Bitmap? Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            return new Bitmap(stream);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or NotSupportedException)
        {
            LogService.Warn("A map tile could not be read", e);
            return null;
        }
    }

    /// <summary>The pin under a screen point (the topmost, drawn last), or null.</summary>
    private SiteMapPin? PinAt(Point point)
    {
        if (Viewport is not { } viewport || Pins is not { } pins) return null;
        for (var i = pins.Count - 1; i >= 0; i--)
        {
            var (x, y) = viewport.ScreenOf(pins[i].Latitude, pins[i].Longitude, Bounds.Width, Bounds.Height);
            var dx = point.X - x;
            var dy = point.Y - y;
            if (dx * dx + dy * dy <= (PinRadius + 3) * (PinRadius + 3)) return pins[i];
        }
        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _pressedAt = _lastDrag = e.GetPosition(this);
        _dragging = false;
        e.Pointer.Capture(this);
        Focus();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (_pressedAt is { } start)
        {
            if (!_dragging && Math.Abs(point.X - start.X) + Math.Abs(point.Y - start.Y) < DragThreshold) return;
            _dragging = true;
            Viewport?.PanBy(point.X - _lastDrag.X, point.Y - _lastDrag.Y);
            _lastDrag = point;
            return;
        }

        var pin = PinAt(point);
        if (ReferenceEquals(pin, _hovered)) return;
        _hovered = pin;
        ToolTip.SetTip(this, pin?.Tooltip);
        ToolTip.SetIsOpen(this, pin is not null);
        Cursor = pin is null ? Cursor.Default : new Cursor(StandardCursorType.Hand);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressedAt is null) return;
        var clicked = !_dragging ? PinAt(e.GetPosition(this)) : null;
        _pressedAt = null;
        _dragging = false;
        e.Pointer.Capture(null);
        if (clicked is not null && PinCommand is { } command && command.CanExecute(clicked)) command.Execute(clicked);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hovered is null) return;
        _hovered = null;
        ToolTip.SetIsOpen(this, false);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Viewport is not { } viewport || e.Delta.Y == 0) return;
        var point = e.GetPosition(this);
        viewport.ZoomAt(e.Delta.Y > 0 ? 1 : -1, point.X, point.Y, Bounds.Width, Bounds.Height);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Viewport is not { } viewport) return;
        const double step = 64;
        switch (e.Key)
        {
            case Key.Left: viewport.PanBy(step, 0); break;
            case Key.Right: viewport.PanBy(-step, 0); break;
            case Key.Up: viewport.PanBy(0, step); break;
            case Key.Down: viewport.PanBy(0, -step); break;
            case Key.OemPlus or Key.Add: viewport.ZoomBy(1); break;
            case Key.OemMinus or Key.Subtract: viewport.ZoomBy(-1); break;
            default: return;
        }
        e.Handled = true;
    }
}
