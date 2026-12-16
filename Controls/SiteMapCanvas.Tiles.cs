using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Services;
using Olympus_2.Services.Maps;

namespace Olympus_2.Controls;

/// <summary>
/// The map's tiles. Only the tiles in view are asked for (no prefetch), and while the zoom moves none at all: the tiles in memory
/// are drawn larger or smaller until it has rested for <see cref="ZoomRest"/>. A tile asked for that left the view before it came
/// is cancelled. Where nothing is known a plain grid is drawn.
/// </summary>
public sealed partial class SiteMapCanvas
{
    /// <summary>How long the zoom stays the same before the tiles of its level are asked for.</summary>
    internal static readonly TimeSpan ZoomRest = TimeSpan.FromMilliseconds(180);

    /// <summary>Tiles kept in memory (256 kB each); the ones drawn longest ago go first.</summary>
    private const int MaxTilesInMemory = 240;

    /// <summary>How many levels up a missing tile is looked for, to fill its place with a part of a larger one.</summary>
    private const int LevelsUp = 7;

    private sealed class LoadedTile(Bitmap picture)
    {
        public Bitmap Picture { get; } = picture;

        /// <summary>The frame it was last drawn in.</summary>
        public long Drawn { get; set; }
    }

    private readonly Dictionary<TileId, LoadedTile> _tiles = new();
    private readonly Dictionary<TileId, CancellationTokenSource> _pending = new();
    private readonly HashSet<TileId> _failed = new();
    private readonly DispatcherTimer _zoomRest = new() { Interval = ZoomRest };
    private double _drawnZoom = double.NaN;
    private bool _zoomMoves;
    private long _frame;

    private void WaitForZoomToRest()
    {
        _zoomMoves = true;
        _zoomRest.Stop();
        _zoomRest.Start();
    }

    private void OnZoomRests()
    {
        _zoomRest.Stop();
        _zoomMoves = false;
        InvalidateVisual();
    }

    /// <summary>Draws the tiles in view; true when one of them is not there yet.</summary>
    private bool DrawTiles(DrawingContext context, MapViewport viewport, double width, double height)
    {
        _frame++;
        var grid = new Pen(Brush("BorderColor"));
        var visible = WebMercator.VisibleTiles(viewport.Centre, viewport.Zoom, width, height).ToList();
        var missing = false;
        foreach (var (tile, left, top, size) in visible)
        {
            // Whole pixels, so no line shows between two tiles that are drawn larger or smaller.
            var rect = new Rect(new Point(Math.Round(left), Math.Round(top)), new Point(Math.Round(left + size), Math.Round(top + size)));
            if (Known(tile) is { } picture)
            {
                context.DrawImage(picture, rect);
                continue;
            }

            missing = true;
            if (!DrawFromOtherLevels(context, tile, rect)) context.DrawRectangle(null, grid, rect);
            if (!_zoomMoves) Request(tile);
        }

        if (!_zoomMoves) CancelAllBut(visible.Select(v => v.Tile).ToHashSet());
        DropOldTiles();
        return missing;
    }

    private Bitmap? Known(TileId tile)
    {
        if (!_tiles.TryGetValue(tile, out var loaded)) return null;
        loaded.Drawn = _frame;
        return loaded.Picture;
    }

    /// <summary>Fills a missing tile's place from a tile in memory of a level above (a part of it, larger) and those of the level below.</summary>
    private bool DrawFromOtherLevels(DrawingContext context, TileId tile, Rect rect)
    {
        var drawn = false;
        for (var up = 1; up <= LevelsUp && tile.Zoom - up >= 0; up++)
        {
            if (Known(new TileId(tile.Zoom - up, tile.X >> up, tile.Y >> up)) is not { } above) continue;
            var parts = 1 << up;
            var part = new Size(above.Size.Width / parts, above.Size.Height / parts);
            context.DrawImage(above, new Rect(new Point((tile.X & (parts - 1)) * part.Width, (tile.Y & (parts - 1)) * part.Height), part), rect);
            drawn = true;
            break;
        }

        var half = new Size(rect.Width / 2, rect.Height / 2);
        for (var quarter = 0; quarter < 4; quarter++)
        {
            var (x, y) = (quarter % 2, quarter / 2);
            if (Known(new TileId(tile.Zoom + 1, tile.X * 2 + x, tile.Y * 2 + y)) is not { } below) continue;
            context.DrawImage(below, new Rect(new Point(rect.X + x * half.Width, rect.Y + y * half.Height), half));
            drawn = true;
        }
        return drawn;
    }

    private void DropOldTiles()
    {
        if (_tiles.Count <= MaxTilesInMemory) return;
        // Not disposed: a frame being composed may still draw one; the GC frees them.
        foreach (var old in _tiles.Where(t => t.Value.Drawn < _frame).OrderBy(t => t.Value.Drawn).Take(MaxTilesInMemory / 4).Select(t => t.Key).ToList())
            _tiles.Remove(old);
    }

    /// <summary>Stops the downloads under way and drops the tiles in memory (the disk cache keeps them).</summary>
    private void ForgetTiles()
    {
        CancelAllBut([]);
        _failed.Clear();
        _tiles.Clear();
    }

    private void CancelAllBut(HashSet<TileId> visible)
    {
        foreach (var tile in _pending.Keys.Where(t => !visible.Contains(t)).ToList())
        {
            _pending.Remove(tile, out var load);
            load!.Cancel();
            load.Dispose();
        }
    }

    /// <summary>Asks the tile source for one tile in view (once; a failed tile waits until the view changes).</summary>
    private void Request(TileId tile)
    {
        if (TileSource is not { } source || _pending.ContainsKey(tile) || _failed.Contains(tile)) return;
        var load = _pending[tile] = new CancellationTokenSource();
        _ = LoadAsync(source, tile, load.Token);
    }

    private async Task LoadAsync(IMapTileSource source, TileId tile, CancellationToken token)
    {
        Bitmap? picture = null;
        try
        {
            var bytes = await source.GetAsync(tile, token).ConfigureAwait(false);
            if (bytes is { Length: > 0 }) picture = Decode(bytes);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (token.IsCancellationRequested) return;
            _pending.Remove(tile, out var load);
            load?.Dispose();
            if (picture is null) _failed.Add(tile);
            else _tiles[tile] = new LoadedTile(picture) { Drawn = _frame };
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
}
