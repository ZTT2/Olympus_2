using System.Collections.Generic;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Models;
using Olympus_2.Services.Maps;

namespace Olympus_2.Controls;

/// <summary>
/// A <see cref="SiteMapCanvas"/> with its buttons Zoom in, Zoom out and Fit all sites. The properties are the canvas's own. The
/// wheel zooms over the buttons too, so nothing around the map ever scrolls while the pointer is on it.
/// </summary>
public partial class SiteMapPane : UserControl
{
    public static readonly StyledProperty<MapViewport?> ViewportProperty = SiteMapCanvas.ViewportProperty.AddOwner<SiteMapPane>();
    public static readonly StyledProperty<IReadOnlyList<SiteMapPin>?> PinsProperty = SiteMapCanvas.PinsProperty.AddOwner<SiteMapPane>();
    public static readonly StyledProperty<IMapTileSource?> TileSourceProperty = SiteMapCanvas.TileSourceProperty.AddOwner<SiteMapPane>();
    public static readonly StyledProperty<ICommand?> PinCommandProperty = SiteMapCanvas.PinCommandProperty.AddOwner<SiteMapPane>();
    public static readonly StyledProperty<string> PinCommandTextProperty = SiteMapCanvas.PinCommandTextProperty.AddOwner<SiteMapPane>();
    public static readonly StyledProperty<ICommand?> MovePinCommandProperty = SiteMapCanvas.MovePinCommandProperty.AddOwner<SiteMapPane>();
    public static readonly StyledProperty<bool> IsPlacingProperty = SiteMapCanvas.IsPlacingProperty.AddOwner<SiteMapPane>();

    public static readonly StyledProperty<GeoPoint?> MarkerProperty =
        SiteMapCanvas.MarkerProperty.AddOwner<SiteMapPane>(new StyledPropertyMetadata<GeoPoint?>(defaultBindingMode: BindingMode.TwoWay));

    /// <summary>What a screen reader calls the map.</summary>
    public static readonly StyledProperty<string> MapNameProperty =
        AvaloniaProperty.Register<SiteMapPane, string>(nameof(MapName), "Site Map");

    private TopLevel? _top;

    public SiteMapPane() => InitializeComponent();

    // At the top of the window and on the way down: a scroll viewer around the map takes the wheel before anything inside it sees it.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _top?.RemoveHandler(PointerWheelChangedEvent, OnWheel);
        _top = null;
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

    public ICommand? PinCommand
    {
        get => GetValue(PinCommandProperty);
        set => SetValue(PinCommandProperty, value);
    }

    public string PinCommandText
    {
        get => GetValue(PinCommandTextProperty);
        set => SetValue(PinCommandTextProperty, value);
    }

    public ICommand? MovePinCommand
    {
        get => GetValue(MovePinCommandProperty);
        set => SetValue(MovePinCommandProperty, value);
    }

    public bool IsPlacing
    {
        get => GetValue(IsPlacingProperty);
        set => SetValue(IsPlacingProperty, value);
    }

    public GeoPoint? Marker
    {
        get => GetValue(MarkerProperty);
        set => SetValue(MarkerProperty, value);
    }

    public string MapName
    {
        get => GetValue(MapNameProperty);
        set => SetValue(MapNameProperty, value);
    }

    /// <summary>Puts the keys on the map.</summary>
    public void FocusMap() => Canvas.Focus();

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Canvas.ZoomIn();

    private void OnZoomOut(object? sender, RoutedEventArgs e) => Canvas.ZoomOut();

    private void OnFitAll(object? sender, RoutedEventArgs e) => Canvas.FitAll();

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.Source is Visual source && (ReferenceEquals(source, this) || this.IsVisualAncestorOf(source))) Canvas.ZoomByWheel(e);
    }
}
