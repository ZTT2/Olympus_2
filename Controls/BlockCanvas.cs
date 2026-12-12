using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Lucide.Avalonia;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// The report designer's canvas: a page-shaped surface with the header, body and footer regions of a test report template, each
/// block drawn as a card (catalogue icon, one-line summary from the sample test session, tags and condition) in reading order.
/// A columns block shows its columns side by side with their cards. Clicking a card selects it; dragging a card or a palette
/// entry and the keyboard (Delete, Alt+Up / Alt+Down, Ctrl+D, Up / Down) edit the layout through <see cref="LayoutEditor"/>
/// and <see cref="ILayoutHost.Apply"/>. With a <see cref="PageMap"/>, page-break markers show where each page starts.
/// </summary>
public partial class BlockCanvas : Decorator
{
    /// <summary>The open draft of the test report template the canvas draws and edits.</summary>
    public static readonly StyledProperty<ILayoutHost?> HostProperty =
        AvaloniaProperty.Register<BlockCanvas, ILayoutHost?>(nameof(Host));

    /// <summary>The sample test session facts the card summaries quote; null describes each block's setup only.</summary>
    public static readonly StyledProperty<SampleFacts?> FactsProperty =
        AvaloniaProperty.Register<BlockCanvas, SampleFacts?>(nameof(Facts));

    /// <summary>The pages of the last rendered preview, for the page-break markers; null draws no markers.</summary>
    public static readonly StyledProperty<PageMap?> PageMapProperty =
        AvaloniaProperty.Register<BlockCanvas, PageMap?>(nameof(PageMap));

    /// <summary>True when the draft changed since the preview was rendered: the page-break markers are drawn greyed.</summary>
    public static readonly StyledProperty<bool> MarkersStaleProperty =
        AvaloniaProperty.Register<BlockCanvas, bool>(nameof(MarkersStale));

    /// <summary>The zoom of the sheets in percent (100 shows a sheet at its base width), kept inside <see cref="SheetZoom"/>'s range. Ctrl and the mouse wheel change it.</summary>
    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<BlockCanvas, double>(nameof(Zoom), SheetZoom.Default, defaultBindingMode: BindingMode.TwoWay,
            coerce: (_, zoom) => SheetZoom.Clamp(zoom));

    internal const string CardClass = "BlockCard";
    internal const string ColumnClass = "BlockColumn";
    internal const string RegionClass = "BlockRegion";
    internal const string SheetClass = "Sheet";
    internal const string SheetLabelClass = "SheetLabel";
    internal const string PdfPageEndClass = "PdfPageEnd";
    private const double StaleMarkerOpacity = 0.4;
    private const double ColumnMinHeight = 36;

    /// <summary>The width of one sheet at 100 % zoom, in device-independent pixels.</summary>
    internal const double SheetBaseWidth = 720;

    private readonly Border _root;
    private readonly StackPanel _regions;
    private readonly ScrollViewer _scroller;
    private readonly LayoutTransformControl _scaler;
    private readonly Canvas _overlay;
    private readonly Border _dropLine;
    private readonly Dictionary<string, Border> _cards = new(StringComparer.Ordinal);
    private readonly List<string> _cardIds = new();
    private readonly List<DropList> _dropLists = new();
    private ILayoutHost? _hooked;
    private bool _attached;

    /// <summary>One list blocks can be dropped into: a region's top-level list or one column of a columns block, with its drawn cards.</summary>
    /// <param name="Offset">The index in the region's list of this list's first card (a body sheet starts after the earlier sheets' blocks).</param>
    /// <param name="EndsWithBreak">True for a body sheet that ends with a Page Break card: a drop below it lands before the break.</param>
    private sealed record DropList(string Region, string? ParentColumnsId, int Column, Control Container, List<(string Id, Control Card)> Cards, int Depth, int Offset = 0, bool EndsWithBreak = false);

    /// <summary>Creates an empty canvas; it draws once <see cref="Host"/> is set.</summary>
    public BlockCanvas()
    {
        Focusable = true;
        _regions = Themed(new StackPanel { Width = SheetBaseWidth }, StackPanel.SpacingProperty, "SpaceXl");
        _scaler = new LayoutTransformControl
        {
            Child = _regions,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
        };
        // Zoomed in, a sheet can be wider than the canvas: it scrolls both ways.
        _scroller = new ScrollViewer
        {
            Content = _scaler,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

        _dropLine = Themed(new Border { Height = 2, IsVisible = false, IsHitTestVisible = false }, Border.BackgroundProperty, "AccentColor");
        _overlay = new Canvas { IsHitTestVisible = false, Children = { _dropLine } };
        _editLayer = new Canvas();

        _root = Themed(new Border { Child = new Panel { Children = { _scroller, _overlay, _editLayer } } }, Border.BackgroundProperty, "SurfaceInsetColor", OrTransparent);
        Themed(_root, Border.PaddingProperty, "SpaceLg", ToThickness);
        Child = _root;

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDropEvent);
        // Tunnel: the scroll viewer would otherwise scroll on the wheel before the canvas could zoom.
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        AddHandler(DoubleTappedEvent, OnDoubleTapped);
        _scroller.PropertyChanged += (_, e) => { if (e.Property == BoundsProperty) OnScrollerBoundsChanged(); };
        _scroller.ScrollChanged += (_, _) => UpdatePageInView();   // the canvas bar's "Page n of N" (RPT-06)
        Rebuild();
    }

    /// <summary>The open draft of the test report template the canvas draws and edits.</summary>
    public ILayoutHost? Host
    {
        get => GetValue(HostProperty);
        set => SetValue(HostProperty, value);
    }

    /// <summary>The sample test session facts the card summaries quote; null describes each block's setup only.</summary>
    public SampleFacts? Facts
    {
        get => GetValue(FactsProperty);
        set => SetValue(FactsProperty, value);
    }

    /// <summary>The pages of the last rendered preview, for the page-break markers; null draws no markers.</summary>
    public PageMap? PageMap
    {
        get => GetValue(PageMapProperty);
        set => SetValue(PageMapProperty, value);
    }

    /// <summary>True when the draft changed since the preview was rendered: the page-break markers are drawn greyed.</summary>
    public bool MarkersStale
    {
        get => GetValue(MarkersStaleProperty);
        set => SetValue(MarkersStaleProperty, value);
    }

    /// <summary>The zoom of the sheets in percent (100 shows a sheet at its base width).</summary>
    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <summary>The ids of the blocks drawn as cards, in reading order (header, body, footer; a columns block before its columns' blocks).</summary>
    public IReadOnlyList<string> CardIds => _cardIds;

    /// <summary>Raised with the problem when a gesture's edit was refused (for example a page break dropped into the header), so the page can show it.</summary>
    public event Action<string>? EditRefused;

    private bool CanEdit => Host is { CanEdit: true };

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HostProperty)
        {
            Hook(_attached ? Host : null);
            Rebuild();
        }
        else if (change.Property == ZoomProperty)
        {
            ApplyZoom();
        }
        else if (change.Property == FactsProperty || change.Property == PageMapProperty || change.Property == MarkersStaleProperty
                 || change.Property == SampleProperty || change.Property == ViewProperty || change.Property == RedlineProperty
                 || change.Property == UnderlayProperty || change.Property == UnderlayOpacityProperty)
        {
            if (change.Property == SampleProperty) EndInlineEdit(commit: false);
            Rebuild();
            if (change.Property == ViewProperty) UpdatePageInView();   // Spread shows no "Page n of N"; the other views once laid out
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Hook(Host);
        HookPictures(true);
        Rebuild();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Hook(null);
        HookPictures(false);
        _rebuildTimer?.Stop();
        EndInlineEdit(commit: true);
        ClearPress();
    }

    private void Hook(ILayoutHost? host)
    {
        if (ReferenceEquals(host, _hooked)) return;
        if (_hooked is not null) _hooked.PropertyChanged -= OnHostPropertyChanged;
        _hooked = host;
        if (_hooked is not null) _hooked.PropertyChanged += OnHostPropertyChanged;
    }

    private void OnHostPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ILayoutHost.SelectedBlockId)) UpdateSelection();
        else if (e.PropertyName is null or "" or nameof(ILayoutHost.Layout) or nameof(ILayoutHost.CanEdit)) Rebuild();
    }

    // ------------------------------------------------------------------ drawing

    private Border BuildCard(ReportBlock block, string region, int depth)
    {
        _cardIds.Add(block.Id);   // before the columns' cards: reading order puts a columns block first
        var description = BlockCatalogue.Find(block.Type);
        var summary = Ink(new TextBlock
        {
            Text = BlockSummaries.Summarize(block, Facts),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        }, "DocumentInkColor", "FontSizeSmall");

        var line = new DockPanel();
        var icon = Themed(new LucideIcon { Kind = IconKind(description?.Icon), VerticalAlignment = VerticalAlignment.Center }, LucideIcon.SizeProperty, "IconSizeSm");
        Themed(icon, LucideIcon.ForegroundProperty, "DocumentInkMutedColor");
        Themed(icon, MarginProperty, "SpaceSm", v => v is double d ? new Thickness(0, 0, d, 0) : default(Thickness));
        DockPanel.SetDock(icon, Dock.Left);
        line.Children.Add(icon);

        var chips = Themed(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }, StackPanel.SpacingProperty, "SpaceXs");
        if (block.HasTag("internal")) chips.Children.Add(StatusBadgeCell.Create("Internal", StatusBadgeCell.Neutral));
        foreach (var tag in block.Tags.Where(t => !string.IsNullOrWhiteSpace(t) && !string.Equals(t, "internal", StringComparison.OrdinalIgnoreCase)))
            chips.Children.Add(StatusBadgeCell.Create(tag, StatusBadgeCell.Neutral));
        if (!string.IsNullOrWhiteSpace(block.When)) chips.Children.Add(StatusBadgeCell.Create("When", StatusBadgeCell.Accent, block.When));
        if (chips.Children.Count > 0)
        {
            DockPanel.SetDock(chips, Dock.Right);
            line.Children.Add(chips);
        }

        line.Children.Add(summary);

        var content = Themed(new StackPanel { Children = { line } }, StackPanel.SpacingProperty, "SpaceSm");
        if (block.Type == "columns" && block.Children is { Count: > 0 } columns)
            content.Children.Add(BuildColumns(block, columns, region, depth));

        var card = Themed(new Border { Tag = block.Id, BorderThickness = new Thickness(1), Child = content }, Border.PaddingProperty, "SpaceSm", ToThickness);
        card.Classes.Add(CardClass);
        Themed(card, Border.CornerRadiusProperty, "SmCornerRadius");
        Themed(card, Border.BackgroundProperty, "DocumentPageColor", OrTransparent);
        _cards[block.Id] = card;
        return card;
    }

    private Grid BuildColumns(ReportBlock block, List<List<ReportBlock>> columns, string region, int depth)
    {
        var grid = new Grid();
        var widths = block.Props["widths"] as JsonArray;
        for (var c = 0; c < columns.Count; c++)
        {
            var star = widths is not null && c < widths.Count && ReadNumber(widths[c]) is double w && w > 0 ? w : 1;
            grid.ColumnDefinitions.Add(new ColumnDefinition(star, GridUnitType.Star));

            var list = Themed(new StackPanel(), StackPanel.SpacingProperty, "SpaceXs");
            var column = Themed(new Border
            {
                Tag = block.Id + "#" + c.ToString(CultureInfo.InvariantCulture),
                BorderThickness = new Thickness(1),
                MinHeight = ColumnMinHeight,
                Child = list,
            }, Border.PaddingProperty, "SpaceXs", ToThickness);
            column.Classes.Add(ColumnClass);
            Themed(column, Border.BorderBrushProperty, "BorderColor");
            Themed(column, Border.CornerRadiusProperty, "SmCornerRadius");
            Themed(column, Border.BackgroundProperty, "DocumentPageColor", OrTransparent);
            if (c > 0) Themed(column, MarginProperty, "SpaceXs", v => v is double d ? new Thickness(d, 0, 0, 0) : default(Thickness));
            Grid.SetColumn(column, c);
            grid.Children.Add(column);

            var cards = new List<(string Id, Control Card)>();
            _dropLists.Add(new DropList(region, block.Id, c, column, cards, depth));
            var items = columns[c]?.Where(b => b is not null).ToList() ?? new List<ReportBlock>();
            if (items.Count == 0) list.Children.Add(Hint("Drop blocks here"));
            foreach (var child in items)
            {
                var card = BuildCard(child, region, depth + 1);
                cards.Add((child.Id, card));
                list.Children.Add(card);
            }
        }

        return grid;
    }

    private static TextBlock Caption(string text) => Ink(new TextBlock { Text = text }, "DocumentInkMutedColor", "FontSizeCaption");

    private static TextBlock Hint(string text) =>
        Ink(new TextBlock { Text = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, "DocumentInkMutedColor", "FontSizeCaption");

    /// <summary>Highlights the selected card (the host's SelectedBlockId) and clears the others.</summary>
    private void UpdateSelection()
    {
        if (_paper)
        {
            UpdatePaperSelection();
            return;
        }

        var selected = Host?.SelectedBlockId;
        foreach (var (id, card) in _cards)
        {
            var on = string.Equals(id, selected, StringComparison.Ordinal);
            card.BorderThickness = new Thickness(on ? 2 : 1);
            Themed(card, Border.BorderBrushProperty, on ? "AccentColor" : "BorderColor");
            Themed(card, Border.BackgroundProperty, on ? "AccentColor10" : "DocumentPageColor", OrTransparent);
        }
    }

    // ------------------------------------------------------------------ theme helpers

    private static T Themed<T>(T control, AvaloniaProperty property, string key, Func<object?, object?>? convert = null) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key, convert));
        return control;
    }

    private static TextBlock Ink(TextBlock text, string brushKey, string sizeKey)
    {
        Themed(text, TextBlock.ForegroundProperty, brushKey);
        return Themed(text, TextBlock.FontSizeProperty, sizeKey);
    }

    private static object? OrTransparent(object? value) => value as IBrush ?? Brushes.Transparent;

    private static object? ToThickness(object? value) => value switch
    {
        double d => new Thickness(d),
        Thickness t => t,
        _ => default(Thickness),
    };

    private static double? ReadNumber(JsonNode? node)
    {
        try
        {
            return node is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number
                && double.TryParse(v.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)
                ? d
                : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The Lucide icon named in the block catalogue ("columns-2" is <see cref="LucideIconKind"/> Columns2); a plain square for an unknown name.</summary>
    internal static LucideIconKind IconKind(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return LucideIconKind.Square;
        var pascal = string.Concat(name.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        return Enum.TryParse<LucideIconKind>(pascal, ignoreCase: true, out var kind) ? kind : LucideIconKind.Square;
    }
}
