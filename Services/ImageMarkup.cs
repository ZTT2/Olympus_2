using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>A ring drawn on a picture to point at something, in parts of the picture's width and height (0 to 1).</summary>
public sealed record MarkupEllipse(double X, double Y, double Width, double Height)
{
    /// <summary>The ring between two corners a drag gave (any order), clamped to the picture.</summary>
    public static MarkupEllipse Between(double x1, double y1, double x2, double y2)
    {
        static double Clamp(double v) => Math.Clamp(v, 0, 1);
        var (left, right) = (Clamp(Math.Min(x1, x2)), Clamp(Math.Max(x1, x2)));
        var (top, bottom) = (Clamp(Math.Min(y1, y2)), Clamp(Math.Max(y1, y2)));
        return new MarkupEllipse(left, top, right - left, bottom - top);
    }

    /// <summary>Too small to be a ring the user meant (a click, not a drag).</summary>
    public bool IsTiny => Width < 0.01 || Height < 0.01;
}

/// <summary>An arrow from its tail (X1, Y1) to its head (X2, Y2), in parts of the picture's width and height (DCM.17).</summary>
public sealed record MarkupArrow(double X1, double Y1, double X2, double Y2)
{
    /// <summary>The arrow a drag gave, clamped to the picture.</summary>
    public static MarkupArrow Between(double x1, double y1, double x2, double y2) =>
        new(Math.Clamp(x1, 0, 1), Math.Clamp(y1, 0, 1), Math.Clamp(x2, 0, 1), Math.Clamp(y2, 0, 1));

    /// <summary>Too short to be an arrow the user meant.</summary>
    public bool IsTiny => Math.Abs(X2 - X1) < 0.01 && Math.Abs(Y2 - Y1) < 0.01;
}

/// <summary>A caption whose top-left corner is at (X, Y), in parts of the picture's width and height (DCM.17).</summary>
public sealed record MarkupCaption(double X, double Y, string Text);

/// <summary>Every mark on one picture: rings, arrows and captions (DCM.17; generic).</summary>
public sealed record MarkupMarks(IReadOnlyList<MarkupEllipse> Rings, IReadOnlyList<MarkupArrow> Arrows, IReadOnlyList<MarkupCaption> Captions)
{
    public static MarkupMarks Empty { get; } = new([], [], []);

    public bool IsEmpty => Rings.Count == 0 && Arrows.Count == 0 && Captions.Count == 0;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The marks kept under "marks" in a geometry JSON object (a key image's GeometryJson); empty when there are none or it can't be read.</summary>
    public static MarkupMarks FromGeometry(string? geometryJson)
    {
        if (string.IsNullOrWhiteSpace(geometryJson)) return Empty;
        try
        {
            if (JsonNode.Parse(geometryJson) is not JsonObject o || o["marks"] is not JsonObject marks) return Empty;
            return marks.Deserialize<MarkupMarks>(Json) is { } m
                ? new MarkupMarks(m.Rings ?? [], m.Arrows ?? [], (m.Captions ?? []).Where(c => !string.IsNullOrWhiteSpace(c.Text)).ToList())
                : Empty;
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    /// <summary><paramref name="geometryJson"/> with "marks" set to these marks (removed when there are none); other keys are kept.</summary>
    public string WithGeometry(string? geometryJson)
    {
        JsonObject o;
        try { o = JsonNode.Parse(string.IsNullOrWhiteSpace(geometryJson) ? "{}" : geometryJson) as JsonObject ?? new JsonObject(); }
        catch (JsonException) { o = new JsonObject(); }
        o.Remove("marks");
        if (!IsEmpty) o["marks"] = JsonSerializer.SerializeToNode(this, Json);
        return o.ToJsonString();
    }
}

/// <summary>
/// Quick markup of a picture (MSG.15; generic, for any picture file): rings, arrows and captions (DCM.17) drawn over the picture and
/// saved as a new PNG, leaving the original file as it was. The mark colour is the theme's error colour.
/// </summary>
public static class ImageMarkup
{
    /// <summary>The file types a picture preview opens.</summary>
    public static readonly IReadOnlySet<string> PictureExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };

    public static bool IsPicture(string? fileName) => PictureExtensions.Contains(System.IO.Path.GetExtension(fileName ?? ""));

    public static bool IsPdf(string? fileName) => string.Equals(System.IO.Path.GetExtension(fileName ?? ""), ".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>The picture with the rings drawn on it, as PNG bytes. Throws <see cref="InvalidOperationException"/> when the bytes are not a picture.</summary>
    public static byte[] Draw(byte[] picture, IReadOnlyList<MarkupEllipse> rings)
    {
        ArgumentNullException.ThrowIfNull(rings);
        return Draw(picture, new MarkupMarks(rings, [], []));
    }

    /// <summary>The picture with every mark drawn on it, as PNG bytes. Throws <see cref="InvalidOperationException"/> when the bytes are not a picture.</summary>
    public static byte[] Draw(byte[] picture, MarkupMarks marks)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(marks);
        using var bitmap = SKBitmap.Decode(picture) ?? throw new InvalidOperationException("That file is not a picture Olympus can read.");
        using var surface = SKSurface.Create(new SKImageInfo(bitmap.Width, bitmap.Height));
        var canvas = surface.Canvas;
        canvas.DrawBitmap(bitmap, 0, 0);
        float w = bitmap.Width, h = bitmap.Height;
        var stroke = Math.Max(3f, Math.Min(w, h) / 150f);
        var colour = SKColor.Parse(ChartStyle.Error);
        using var paint = new SKPaint { Color = colour, Style = SKPaintStyle.Stroke, StrokeWidth = stroke, IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        foreach (var ring in marks.Rings)
            canvas.DrawOval(SKRect.Create((float)(ring.X * w), (float)(ring.Y * h), (float)(ring.Width * w), (float)(ring.Height * h)), paint);
        foreach (var arrow in marks.Arrows)
            foreach (var (from, to) in ArrowLines(arrow.X1 * w, arrow.Y1 * h, arrow.X2 * w, arrow.Y2 * h, stroke * 5))
                canvas.DrawLine((float)from.X, (float)from.Y, (float)to.X, (float)to.Y, paint);
        if (marks.Captions.Count > 0)
        {
            using var font = new SKFont(SKTypeface.Default, Math.Max(12f, Math.Min(w, h) / 30f));
            using var fill = new SKPaint { Color = colour, IsAntialias = true };
            using var back = new SKPaint { Color = new SKColor(0, 0, 0, 170), IsAntialias = true };
            foreach (var caption in marks.Captions)
            {
                float x = (float)(caption.X * w), y = (float)(caption.Y * h);
                float width = font.MeasureText(caption.Text), pad = font.Size / 4;
                canvas.DrawRect(SKRect.Create(x, y, width + 2 * pad, font.Size * 1.3f + pad), back);
                canvas.DrawText(caption.Text, x + pad, y + font.Size, SKTextAlign.Left, font, fill);
            }
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>The three lines of an arrow (shaft and the two sides of its head, <paramref name="head"/> long), in the picture's units.</summary>
    public static IReadOnlyList<((double X, double Y) From, (double X, double Y) To)> ArrowLines(double x1, double y1, double x2, double y2, double head)
    {
        var angle = Math.Atan2(y2 - y1, x2 - x1);
        (double, double) Side(double turn) => (x2 - head * Math.Cos(angle - turn), y2 - head * Math.Sin(angle - turn));
        return [((x1, y1), (x2, y2)), ((x2, y2), Side(Math.PI / 7)), ((x2, y2), Side(-Math.PI / 7))];
    }

    /// <summary>"photo-marked.png" for "photo.jpg".</summary>
    public static string MarkedName(string fileName) => System.IO.Path.GetFileNameWithoutExtension(fileName) + "-marked.png";
}
