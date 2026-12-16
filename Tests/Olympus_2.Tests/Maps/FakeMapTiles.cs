using System.Globalization;
using Olympus_2.Services.Maps;
using SkiaSharp;

namespace Olympus_2.Tests.Maps;

/// <summary>
/// Map tiles drawn here instead of downloaded: a light or dark land colour with streets and the tile's zoom, column and row on
/// it, so a picture shows which tile stands where. Records every tile asked for.
/// </summary>
internal sealed class FakeMapTiles(bool dark = false) : IMapTileSource
{
    private readonly Dictionary<TileId, byte[]> _drawn = new();

    public List<TileId> Asked { get; } = [];

    public bool IsOffline => false;

    public Task<byte[]?> GetAsync(TileId tile, CancellationToken ct)
    {
        lock (_drawn)
        {
            Asked.Add(tile);
            if (!_drawn.TryGetValue(tile, out var png)) _drawn[tile] = png = Draw(tile);
            return Task.FromResult<byte[]?>(png);
        }
    }

    private byte[] Draw(TileId tile)
    {
        using var surface = SKSurface.Create(new SKImageInfo(WebMercator.TileSize, WebMercator.TileSize));
        var canvas = surface.Canvas;
        canvas.Clear((tile.X + tile.Y) % 2 == 0 == dark ? new SKColor(0x3A, 0x42, 0x48) : new SKColor(0xE8, 0xE6, 0xDC));
        using var line = new SKPaint { Color = new SKColor(0x9F, 0xB8, 0xC8), StrokeWidth = 3, IsAntialias = true, Style = SKPaintStyle.Stroke };
        canvas.DrawLine(0, 60, 256, 200, line);
        canvas.DrawLine(80, 0, 190, 256, line);
        line.StrokeWidth = 1;
        canvas.DrawRect(0, 0, 256, 256, line);
        using var text = new SKPaint { Color = new SKColor(0x7A, 0x7A, 0x7A), IsAntialias = true };
        using var font = new SKFont(SKTypeface.Default, 14);
        canvas.DrawText(string.Create(CultureInfo.InvariantCulture, $"{tile.Zoom}/{tile.X}/{tile.Y}"), 8, 20, font, text);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }
}
