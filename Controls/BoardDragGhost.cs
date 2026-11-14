using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace Olympus_2.Controls;

/// <summary>
/// The picture of a card that follows the pointer while the card is dragged. A drag-and-drop (DoDragDropAsync)
/// draws nothing itself, so without this the card only jumps when it is dropped. The ghost is a snapshot of the card
/// on the window's overlay layer, or, in a window that has none (the app's main window), on the outermost panel of
/// the window; the card itself is dimmed until the drag ends. While it is shown the window
/// accepts the drag everywhere, so the ghost also follows over places that are not drop targets (those still refuse
/// the drop). Dispose it when the drag ends.
/// </summary>
public sealed class BoardDragGhost : IDisposable
{
    private const double GhostOpacity = 0.9;
    private const double SourceOpacity = 0.35;

    private readonly TopLevel _topLevel;
    private readonly Panel _layer;
    private readonly TranslateTransform _position = new();
    private readonly Visual _source;
    private readonly double _sourceOpacity;
    private readonly bool _allowedDrop;
    private readonly Point _grab;
    private readonly RenderTargetBitmap _picture;

    private BoardDragGhost(TopLevel topLevel, Panel layer, Visual source, Point grab, RenderTargetBitmap picture)
    {
        _topLevel = topLevel;
        _layer = layer;
        _source = source;
        _grab = grab;
        _picture = picture;
        Image = new Image
        {
            Source = picture, Width = source.Bounds.Width, Height = source.Bounds.Height,
            Opacity = GhostOpacity, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = _position, ZIndex = int.MaxValue
        };
        // On a grid the picture lies over every cell, so it is not clipped to the first one.
        Grid.SetRowSpan(Image, int.MaxValue);
        Grid.SetColumnSpan(Image, int.MaxValue);
        _layer.Children.Add(Image);
        _sourceOpacity = source.Opacity;
        source.Opacity = SourceOpacity;
        _allowedDrop = DragDrop.GetAllowDrop(topLevel);
        DragDrop.SetAllowDrop(topLevel, true);
        topLevel.AddHandler(DragDrop.DragOverEvent, OnDragOver, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>The ghost's picture.</summary>
    public Image Image { get; }

    /// <summary>Where the picture's top left corner is, in the window.</summary>
    public Point Position => _layer.TranslatePoint(new Point(_position.X, _position.Y), _topLevel) ?? default;

    /// <summary>The panel the picture is drawn on: the overlay layer, or the outermost plain panel or grid of the window.</summary>
    private static Panel? LayerFor(Visual card) =>
        OverlayLayer.GetOverlayLayer(card)
        ?? card.GetVisualAncestors().OfType<Panel>().LastOrDefault(p => p.GetType() == typeof(Panel) || p.GetType() == typeof(Grid));

    /// <summary>
    /// Shows a ghost of <paramref name="card"/>, held at <paramref name="grab"/> (a point of the card), with the
    /// pointer at <paramref name="pointer"/> (a point of the window). Null when the card is not on screen.
    /// </summary>
    public static BoardDragGhost? Show(Visual card, Point grab, Point pointer)
    {
        if (TopLevel.GetTopLevel(card) is not { } topLevel || LayerFor(card) is not { } layer) return null;
        var size = card.Bounds.Size;
        if (size.Width < 1 || size.Height < 1) return null;
        var scale = topLevel.RenderScaling;
        var picture = new RenderTargetBitmap(
            new PixelSize((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale)), new Vector(96 * scale, 96 * scale));
        picture.Render(card);
        var ghost = new BoardDragGhost(topLevel, layer, card, grab, picture);
        ghost.MoveTo(pointer);
        return ghost;
    }

    /// <summary>Puts the ghost where the pointer is (a point of the window), held where the card was grabbed.</summary>
    public void MoveTo(Point pointer)
    {
        var inLayer = _topLevel.TranslatePoint(pointer, _layer) ?? pointer;
        _position.X = inLayer.X - _grab.X;
        _position.Y = inLayer.Y - _grab.Y;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        MoveTo(e.GetPosition(_topLevel));
        if (!e.Handled) e.DragEffects = DragDropEffects.None;   // over no drop target: follow the pointer, refuse the drop
    }

    public void Dispose()
    {
        _topLevel.RemoveHandler(DragDrop.DragOverEvent, OnDragOver);
        DragDrop.SetAllowDrop(_topLevel, _allowedDrop);
        _layer.Children.Remove(Image);
        _source.Opacity = _sourceOpacity;
        _picture.Dispose();
    }
}
