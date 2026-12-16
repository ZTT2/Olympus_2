using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data;
using Avalonia.Media;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Maps;

namespace Olympus_2.Controls;

/// <summary>
/// The Site Map's map (glossary: Site Map): OpenStreetMap tiles from <see cref="TileSource"/> under a pin per site, coloured by
/// its tone (the theme's error, warning, success or muted colour); pins that would overlap share a count mark
/// (<see cref="SiteMarkIndex"/>). This file holds the properties and the drawing; the tiles are in <c>.Tiles.cs</c>, the moving
/// zoom in <c>.Motion.cs</c>, pointer, wheel and keys in <c>.Input.cs</c>. The map is always shown through
/// <see cref="SiteMapPane"/>, which adds the zoom buttons.
/// </summary>
public sealed partial class SiteMapCanvas : Control
{
    /// <summary>Shown over the map while tiles can't be downloaded.</summary>
    public const string OfflineText = "Map tiles unavailable offline";

    private const double PinRadius = 8;

    public static readonly StyledProperty<MapViewport?> ViewportProperty =
        AvaloniaProperty.Register<SiteMapCanvas, MapViewport?>(nameof(Viewport));

    public static readonly StyledProperty<IReadOnlyList<SiteMapPin>?> PinsProperty =
        AvaloniaProperty.Register<SiteMapCanvas, IReadOnlyList<SiteMapPin>?>(nameof(Pins));

    public static readonly StyledProperty<IMapTileSource?> TileSourceProperty =
        AvaloniaProperty.Register<SiteMapCanvas, IMapTileSource?>(nameof(TileSource));

    public static readonly StyledProperty<ICommand?> PinCommandProperty =
        AvaloniaProperty.Register<SiteMapCanvas, ICommand?>(nameof(PinCommand));

    public static readonly StyledProperty<string> PinCommandTextProperty =
        AvaloniaProperty.Register<SiteMapCanvas, string>(nameof(PinCommandText), "Open in Site Workspace");

    public static readonly StyledProperty<ICommand?> MovePinCommandProperty =
        AvaloniaProperty.Register<SiteMapCanvas, ICommand?>(nameof(MovePinCommand));

    public static readonly StyledProperty<bool> IsPlacingProperty =
        AvaloniaProperty.Register<SiteMapCanvas, bool>(nameof(IsPlacing));

    public static readonly StyledProperty<GeoPoint?> MarkerProperty =
        AvaloniaProperty.Register<SiteMapCanvas, GeoPoint?>(nameof(Marker), defaultBindingMode: BindingMode.TwoWay);

    private SiteMarkIndex? _marks;

    /// <summary>The count mark whose sites are spread out around it, after a click on it.</summary>
    private SiteMark? _spread;

    static SiteMapCanvas() => AffectsRender<SiteMapCanvas>(ViewportProperty, PinsProperty, TileSourceProperty, IsPlacingProperty, MarkerProperty);

    public SiteMapCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        ContextRequested += OnContextRequested;
        _zoomRest.Tick += (_, _) => OnZoomRests();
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

    /// <summary>What <see cref="PinCommand"/> is called in a pin's menu.</summary>
    public string PinCommandText
    {
        get => GetValue(PinCommandTextProperty);
        set => SetValue(PinCommandTextProperty, value);
    }

    /// <summary>Move Pin in a pin's menu, run with the <see cref="SiteMapPin"/>; null: the menu doesn't have it.</summary>
    public ICommand? MovePinCommand
    {
        get => GetValue(MovePinCommandProperty);
        set => SetValue(MovePinCommandProperty, value);
    }

    /// <summary>Placing mode: a click sets <see cref="Marker"/>, and pins and count marks don't answer.</summary>
    public bool IsPlacing
    {
        get => GetValue(IsPlacingProperty);
        set => SetValue(IsPlacingProperty, value);
    }

    /// <summary>The location marker's place, or null while there is none.</summary>
    public GeoPoint? Marker
    {
        get => GetValue(MarkerProperty);
        set => SetValue(MarkerProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ViewportProperty)
        {
            if (change.OldValue is MapViewport old) old.Changed -= OnViewportChanged;
            if (change.NewValue is MapViewport viewport && TopLevel.GetTopLevel(this) is not null) Follow(viewport);
        }
        else if (change.Property == TileSourceProperty)
        {
            ForgetTiles();
        }
        else if (change.Property == PinsProperty)
        {
            (_marks, _spread, _current) = (null, null, null);
            SetHovered(null);
        }
        else if (change.Property == IsPlacingProperty)
        {
            (_spread, _current) = (null, null);
            SetHovered(null);
            Cursor = IsPlacing ? CrossCursor : Avalonia.Input.Cursor.Default;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Viewport is { } viewport) Follow(viewport);
        ThemeService.Changed += InvalidateVisual;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (Viewport is { } viewport) viewport.Changed -= OnViewportChanged;
        ThemeService.Changed -= InvalidateVisual;
        StopMoving();
        ForgetFrame();
        OnZoomRests();
        ForgetTiles();
    }

    private void Follow(MapViewport viewport)
    {
        viewport.Changed -= OnViewportChanged;
        viewport.Changed += OnViewportChanged;
        viewport.SetSize(Bounds.Width, Bounds.Height);
        _drawnZoom = viewport.Zoom;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Viewport?.SetSize(e.NewSize.Width, e.NewSize.Height);
    }

    private void OnViewportChanged()
    {
        if (Viewport is { } viewport && viewport.Zoom != _drawnZoom)
        {
            _drawnZoom = viewport.Zoom;
            (_spread, _current) = (null, null);
            SetHovered(null);
            WaitForZoomToRest();
        }
        _failed.Clear();   // a tile that failed may be had now (the source itself waits before asking again)
        InvalidateVisual();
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

    private FormattedText Text(string text, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, weight),
            Size("FontSizeCaption", 12), brush);

    /// <summary>One thing drawn for sites and where it is on the screen: a single pin, or a count mark when <see cref="Pin"/> is null.</summary>
    internal sealed record Shown(SiteMark Mark, SiteMapPin? Pin, Point Centre, double Radius)
    {
        public string Tooltip => Pin?.Tooltip ?? CountTooltip(Mark);

        public bool IsSameAs(Shown? other) => other is not null && ReferenceEquals(Mark, other.Mark) && ReferenceEquals(Pin, other.Pin);
    }

    /// <summary>The tooltip, with what a click on a pin does on this map: "Click to open in Site Workspace".</summary>
    internal string TooltipOf(Shown shown) => shown.Pin is null || PinCommand is null || PinCommandText.Length == 0
        ? shown.Tooltip
        : $"{shown.Tooltip}{Environment.NewLine}Click to {char.ToLowerInvariant(PinCommandText[0])}{PinCommandText[1..]}";

    private static string CountTooltip(SiteMark mark)
    {
        const int named = 6;
        var names = mark.Pins.OrderByDescending(p => p.Tone).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Select(p => p.Name).ToList();
        var lines = new List<string> { mark.Count.Plural("site") };
        lines.AddRange(names.Take(named));
        if (names.Count > named) lines.Add($"and {names.Count - named} more");
        lines.Add("Click to see them apart");
        return string.Join(Environment.NewLine, lines);
    }

    private static double RadiusOf(SiteMark mark) => mark.Count switch { 1 => PinRadius, < 10 => 15, < 100 => 17, _ => 20 };

    /// <summary>What is drawn for the pins now, back to front, in the part of the world in view; sites spread out come last.</summary>
    internal List<Shown> ShownNow()
    {
        var shown = new List<Shown>();
        if (Viewport is not { } viewport || Pins is not { Count: > 0 } pins) return shown;
        var (width, height) = (Bounds.Width, Bounds.Height);
        _marks ??= new SiteMarkIndex(pins);
        foreach (var mark in _marks.At(viewport.Zoom))
        {
            if (ReferenceEquals(mark, _spread)) continue;
            var (x, y) = viewport.ScreenOf(mark.World, width, height);
            var radius = RadiusOf(mark);
            if (x < -radius || y < -radius || x > width + radius || y > height + radius) continue;
            shown.Add(new Shown(mark, mark.IsCount ? null : mark.Pins[0], new Point(x, y), radius));
        }

        if (_spread is { } spread)
        {
            var (x, y) = viewport.ScreenOf(spread.World, width, height);
            foreach (var (pin, (dx, dy)) in spread.Pins.Zip(SiteMarkIndex.SpreadOffsets(spread.Count)))
                shown.Add(new Shown(spread, pin, new Point(x + dx, y + dy), PinRadius));
        }
        return shown;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var (width, height) = (Bounds.Width, Bounds.Height);
        if (Viewport is not { } viewport || width < 1 || height < 1) return;

        context.DrawRectangle(Brush("SurfaceInsetColor"), null, new Rect(0, 0, width, height));
        var anyMissing = DrawTiles(context, viewport, width, height);
        DrawSites(context, viewport, width, height);
        if (IsPlacing && Marker is { } marker) DrawMarker(context, MarkerTip(viewport, marker));

        // What lies over the tiles has the card colour: BackgroundColor is transparent in both themes.
        var face = Brush("CardBackgroundColor");
        var attribution = Text(OsmHttp.Attribution, Brush("MutedForegroundColor"));
        var box = new Rect(width - attribution.Width - 8, height - attribution.Height - 4, attribution.Width + 8, attribution.Height + 4);
        context.DrawRectangle(face, null, box);
        context.DrawText(attribution, new Point(box.X + 4, box.Y + 2));

        if (anyMissing && TileSource is not { IsOffline: false })
        {
            var offline = Text(OfflineText, Brush("ForegroundColor"));
            var note = new Rect(8, height - offline.Height - 16, offline.Width + 16, offline.Height + 8);
            context.DrawRectangle(face, new Pen(Brush("BorderColor")), note);
            context.DrawText(offline, new Point(note.X + 8, note.Y + 4));
        }

        if (_showsFocus) context.DrawRectangle(null, new Pen(Brush("FocusRingColor"), 2), new Rect(1, 1, width - 2, height - 2));
    }

    private void DrawSites(DrawingContext context, MapViewport viewport, double width, double height)
    {
        var face = Brush("CardBackgroundColor");
        var text = Brush("ForegroundColor");
        var line = Brush("OutlineColor");
        var edge = new Pen(face, 2);
        // While a site is placed, the other sites step back behind the marker.
        using var _ = context.PushOpacity(IsPlacing ? 0.55 : 1);
        var shown = ShownNow();
        if (_spread is { } spread)
        {
            var (x, y) = viewport.ScreenOf(spread.World, width, height);
            foreach (var pin in shown.Where(s => ReferenceEquals(s.Mark, spread)))
            {
                context.DrawLine(new Pen(face, 4), new Point(x, y), pin.Centre);
                context.DrawLine(new Pen(line, 1.5), new Point(x, y), pin.Centre);
            }
            context.DrawEllipse(line, edge, new Point(x, y), 4, 4);
        }

        foreach (var item in shown)
        {
            var radius = item.Radius + (item.IsSameAs(_hovered) ? 2 : 0);
            context.DrawEllipse(ToneBrush(item.Pin?.Tone ?? item.Mark.Tone), edge, item.Centre, radius, radius);
            if (item.Pin is null)
            {
                // The tone is a wide ring and the number stands on the card colour: easy to read in every tone and theme.
                context.DrawEllipse(face, null, item.Centre, radius - 4, radius - 4);
                var number = Text(item.Mark.Count.ToString(CultureInfo.CurrentCulture), text, FontWeight.SemiBold);
                context.DrawText(number, new Point(item.Centre.X - number.Width / 2, item.Centre.Y - number.Height / 2));
            }
            if (item.IsSameAs(_current))
                context.DrawEllipse(null, new Pen(Brush("FocusRingColor"), 3), item.Centre, radius + 4, radius + 4);
        }
    }

    private const double MarkerHead = 12;
    private const double MarkerHeight = 32;

    /// <summary>Where the marker's tip is on the screen.</summary>
    private Point MarkerTip(MapViewport viewport, GeoPoint place)
    {
        var (x, y) = viewport.ScreenOf(place.Latitude, place.Longitude, Bounds.Width, Bounds.Height);
        return new Point(x, y);
    }

    /// <summary>The location marker: a drop whose tip is the place, so it looks like none of the round pins.</summary>
    private void DrawMarker(DrawingContext context, Point tip)
    {
        var face = Brush("CardBackgroundColor");
        var head = new Point(tip.X, tip.Y - MarkerHeight + MarkerHead);
        var shape = new StreamGeometry();
        using (var draw = shape.Open())
        {
            draw.BeginFigure(tip, true);
            draw.LineTo(new Point(head.X - MarkerHead * 0.866, head.Y + MarkerHead * 0.5));
            draw.ArcTo(new Point(head.X + MarkerHead * 0.866, head.Y + MarkerHead * 0.5), new Size(MarkerHead, MarkerHead), 0, true, SweepDirection.Clockwise);
            draw.EndFigure(true);
        }
        context.DrawGeometry(Brush("AccentColor"), new Pen(face, 2, lineJoin: PenLineJoin.Round), shape);
        context.DrawEllipse(face, null, head, 4, 4);
    }
}
