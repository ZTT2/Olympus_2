using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;

namespace Olympus_2.Models;

/// <summary>Which signature picture: the full signature printed on signed reports, or the account's initials (SET.04).</summary>
public enum SignatureKind
{
    Full,
    Initials
}

/// <summary>
/// A signature drawn with the mouse or a pen on the signature pad (SET.04): strokes of points in the pad's own units. Rendered to a
/// PNG of dark ink on white, which <c>UserSignatures.Normalise</c> then makes transparent like an imported picture.
/// </summary>
public sealed class SignatureInk
{
    private readonly List<List<(double X, double Y)>> _strokes = [];

    /// <summary>The strokes so far; a stroke is the points from pen down to pen up.</summary>
    public IReadOnlyList<IReadOnlyList<(double X, double Y)>> Strokes => _strokes;

    /// <summary>Something is drawn (a stroke of two points or more).</summary>
    public bool HasInk => _strokes.Any(s => s.Count > 1);

    /// <summary>The ink changed (a point added or the pad cleared): the pad redraws.</summary>
    public event EventHandler? Changed;

    /// <summary>Pen down: a new stroke starts at <paramref name="x"/>, <paramref name="y"/>.</summary>
    public void Begin(double x, double y)
    {
        _strokes.Add([(x, y)]);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Pen moved: the current stroke goes on to <paramref name="x"/>, <paramref name="y"/>.</summary>
    public void Extend(double x, double y)
    {
        if (_strokes.Count == 0)
        {
            Begin(x, y);
            return;
        }
        _strokes[^1].Add((x, y));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Clear: the pad is empty again.</summary>
    public void Clear()
    {
        _strokes.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The strokes as a PNG: black ink, <paramref name="penWidth"/> wide, on white, cropped to the ink with a small margin and
    /// drawn <paramref name="scale"/> times the pad's size. Null when nothing is drawn.
    /// </summary>
    public byte[]? ToPng(double scale = 2, float penWidth = 3)
    {
        var drawn = _strokes.Where(s => s.Count > 1).ToList();
        if (drawn.Count == 0) return null;
        var points = drawn.SelectMany(s => s).ToList();
        var margin = penWidth * 2;
        var left = points.Min(p => p.X) - margin;
        var top = points.Min(p => p.Y) - margin;
        var width = Math.Max(1, (int)Math.Ceiling((points.Max(p => p.X) + margin - left) * scale));
        var height = Math.Max(1, (int)Math.Ceiling((points.Max(p => p.Y) + margin - top) * scale));

        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint
            {
                Color = SKColors.Black, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = (float)(penWidth * scale),
                StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round
            };
            foreach (var stroke in drawn)
            {
                using var path = new SKPath();
                path.MoveTo((float)((stroke[0].X - left) * scale), (float)((stroke[0].Y - top) * scale));
                foreach (var (x, y) in stroke.Skip(1)) path.LineTo((float)((x - left) * scale), (float)((y - top) * scale));
                canvas.DrawPath(path, paint);
            }
        }
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }
}
