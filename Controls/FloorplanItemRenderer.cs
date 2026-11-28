using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// Draws floorplan items (symbols, text boxes, images) in architectural plan view. Each item is
/// drawn in its own local frame (origin at the centre, x right, y towards the item's "front"), then
/// mirrored, rotated and placed. Shared by the editor canvas, the PNG export and the report.
/// </summary>
public static class FloorplanItemRenderer
{
    /// <summary>Screen distance of the rotate handle above the item.</summary>
    public const double RotateHandleOffset = 24;

    private static readonly Dictionary<string, Bitmap?> ImageCache = new();

    public static Bitmap? LoadImage(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (ImageCache.TryGetValue(path, out var bmp)) return bmp;
        bmp = ImageService.TryLoad(path);
        // A failed load is not kept: the file may appear later (an asset folder still syncing).
        if (bmp is not null) ImageCache[path] = bmp;
        return bmp;
    }

    /// <summary>Screen position of the resize handle (the item's local bottom-right corner).</summary>
    public static Point ResizeHandle(FloorplanItem item, FloorplanView view) =>
        view.ToScreen(item.ToWorld(new Point(item.Width / 2, item.Height / 2)));

    /// <summary>Screen position of the rotate handle (above the item's local top edge).</summary>
    public static Point RotateHandle(FloorplanItem item, FloorplanView view)
    {
        var top = view.ToScreen(item.ToWorld(new Point(0, -item.Height / 2)));
        var a = item.Rotation * Math.PI / 180;
        // Local "up" (0, -1) rotated into screen space.
        return new Point(top.X + Math.Sin(a) * RotateHandleOffset, top.Y - Math.Cos(a) * RotateHandleOffset);
    }

    public static void Draw(DrawingContext ctx, FloorplanItem item, FloorplanView view, FloorplanPalette pal)
    {
        var w = item.Width * view.Scale;
        var h = item.Height * view.Scale;
        if (w < 0.5 || h < 0.5) return;

        var c = view.ToScreen(item.Center);
        var rot = Matrix.CreateRotation(item.Rotation * Math.PI / 180);
        var place = rot * Matrix.CreateTranslation(c.X, c.Y);
        var mirror = item.Mirrored ? Matrix.CreateScale(-1, 1) : Matrix.Identity;

        var custom = ColorParser.TryParse(item.Color, out var col);
        IBrush stroke = custom ? new SolidColorBrush(col) : pal.SymbolStroke;
        IBrush fill = custom ? new SolidColorBrush(col, 0.18) : pal.SymbolFill;
        var lw = Math.Clamp(0.02 * view.Scale, 1, 2.5);
        var pen = new Pen(stroke, lw, lineJoin: PenLineJoin.Round, lineCap: PenLineCap.Round);
        var thin = new Pen(stroke, Math.Max(0.75, lw * 0.6), lineCap: PenLineCap.Round);
        var dashed = new Pen(stroke, Math.Max(0.75, lw * 0.6), new DashStyle(new double[] { 3, 3 }, 0));

        var box = new Rect(-w / 2, -h / 2, w, h);

        if (item.IsText)
        {
            using (ctx.PushTransform(place))
                DrawText(ctx, item, box, view, pal, custom ? stroke : pal.Text);
            return;
        }

        if (item.IsImage)
        {
            using (ctx.PushTransform(place))
            {
                var img = LoadImage(item.ImagePath);
                if (img is not null)
                {
                    using (ctx.PushOpacity(Math.Clamp(item.Opacity, 0.05, 1)))
                        ctx.DrawImage(img, box);
                }
                else
                {
                    ctx.DrawRectangle(fill, dashed, box);
                    Caption(ctx, "Image not found", box, pal.TextMuted, 11);
                }
            }

            return;
        }

        using (ctx.PushTransform(mirror * place))
            DrawSymbol(ctx, item.Kind, box, pen, thin, dashed, fill, stroke);

        // Captions are drawn rotated but never mirrored, so they stay readable.
        using (ctx.PushTransform(place))
        {
            var caption = item.Kind switch
            {
                FloorplanSymbols.XrayTable => "TABLE",
                FloorplanSymbols.WallBucky => "BUCKY",
                _ => null
            };
            if (caption is not null && w > 70 && h > 22)
                Caption(ctx, caption, item.Kind == FloorplanSymbols.WallBucky ? new Rect(box.X, box.Y + h * 0.3, w, h * 0.7) : box,
                    stroke, Math.Clamp(h * 0.16, 8, 12));
        }

        if (!string.IsNullOrWhiteSpace(item.Label))
        {
            var b = item.Bounds;
            var p = view.ToScreen(new Point(b.Center.X, b.Bottom));
            FloorplanRenderer.DrawTagAt(ctx, pal, new Point(p.X, p.Y + 10), item.Label!);
        }
    }

    /// <summary>Selection outline and the resize / rotate handles (screen space).</summary>
    public static void DrawSelection(DrawingContext ctx, FloorplanItem item, FloorplanView view, FloorplanPalette pal, bool readOnly)
    {
        var corners = item.Corners();
        var outline = new Pen(pal.Accent, 1, new DashStyle(new double[] { 4, 3 }, 0));
        for (var i = 0; i < 4; i++)
            ctx.DrawLine(outline, view.ToScreen(corners[i]), view.ToScreen(corners[(i + 1) % 4]));
        if (readOnly) return;

        var top = view.ToScreen(item.ToWorld(new Point(0, -item.Height / 2)));
        var rh = RotateHandle(item, view);
        ctx.DrawLine(new Pen(pal.Accent, 1), top, rh);
        ctx.DrawEllipse(pal.Background, new Pen(pal.Accent, 1.5), rh, 5.5, 5.5);

        var r = ResizeHandle(item, view);
        ctx.DrawRectangle(pal.Background, new Pen(pal.Accent, 1.5), new Rect(r.X - 5, r.Y - 5, 10, 10));
    }

    // ------------------------------------------------------------------ symbols

    private static void DrawSymbol(DrawingContext ctx, string kind, Rect b, Pen pen, Pen thin, Pen dashed, IBrush fill, IBrush stroke)
    {
        double x0 = b.Left, y0 = b.Top, x1 = b.Right, y1 = b.Bottom, w = b.Width, h = b.Height;
        switch (kind)
        {
            case FloorplanSymbols.Door:
            {
                // Opening along the top edge, hinge at top-left, leaf swung open into the room.
                Jambs(ctx, pen, x0, x1, y0);
                ctx.DrawLine(new Pen(pen.Brush, pen.Thickness * 1.6, lineCap: PenLineCap.Square), new Point(x0, y0), new Point(x0, y1));
                ctx.DrawGeometry(null, dashed, Arc(new Point(x1, y0), new Point(x0, y1), new Size(w, h)));
                break;
            }
            case FloorplanSymbols.DoubleDoor:
            {
                var xm = (x0 + x1) / 2;
                Jambs(ctx, pen, x0, x1, y0);
                var leaf = new Pen(pen.Brush, pen.Thickness * 1.6, lineCap: PenLineCap.Square);
                ctx.DrawLine(leaf, new Point(x0, y0), new Point(x0, y1));
                ctx.DrawLine(leaf, new Point(x1, y0), new Point(x1, y1));
                ctx.DrawGeometry(null, dashed, Arc(new Point(xm, y0), new Point(x0, y1), new Size(w / 2, h)));
                ctx.DrawGeometry(null, dashed, Arc(new Point(x1, y1), new Point(xm, y0), new Size(w / 2, h)));
                break;
            }
            case FloorplanSymbols.SlidingDoor:
            {
                var pw = w * 0.55;
                ctx.DrawRectangle(fill, pen, new Rect(x0, y0, pw, h / 2));
                ctx.DrawRectangle(fill, pen, new Rect(x1 - pw, y0 + h / 2, pw, h / 2));
                Jambs(ctx, pen, x0, x1, y0 + h / 2);
                break;
            }
            case FloorplanSymbols.Window:
                ctx.DrawRectangle(fill, pen, b);
                ctx.DrawLine(thin, new Point(x0, y0 + h / 3), new Point(x1, y0 + h / 3));
                ctx.DrawLine(thin, new Point(x0, y0 + 2 * h / 3), new Point(x1, y0 + 2 * h / 3));
                break;

            case FloorplanSymbols.WallBucky:
            {
                // Wall plate at the back, detector housing in front with three AEC chambers.
                ctx.DrawRectangle(stroke, null, new Rect(x0, y0, w, Math.Max(2, h * 0.14)));
                var det = new Rect(x0 + w * 0.08, y0 + h * 0.22, w * 0.84, h * 0.78);
                ctx.DrawRectangle(fill, pen, det, 3, 3);
                var cy = det.Top + det.Height * 0.3;
                var r = Math.Min(det.Width, det.Height) * 0.07;
                foreach (var fx in new[] { 0.3, 0.5, 0.7 })
                    ctx.DrawEllipse(null, thin, new Point(det.Left + det.Width * fx, cy), r, r);
                ctx.DrawLine(thin, new Point(x0 + w * 0.08, y0 + h * 0.22), new Point(x0 + w * 0.08, y0 + h * 0.14));
                ctx.DrawLine(thin, new Point(x1 - w * 0.08, y0 + h * 0.22), new Point(x1 - w * 0.08, y0 + h * 0.14));
                break;
            }
            case FloorplanSymbols.XrayTable:
            {
                ctx.DrawRectangle(fill, pen, b, 4, 4);
                var top = b.Deflate(new Thickness(w * 0.04, h * 0.1));
                ctx.DrawRectangle(null, thin, top, 3, 3);
                // Central ray cross-hair and the head end.
                ctx.DrawLine(dashed, new Point(0, top.Top), new Point(0, top.Bottom));
                ctx.DrawLine(dashed, new Point(top.Left, 0), new Point(top.Right, 0));
                var hr = Math.Min(h * 0.18, w * 0.06);
                ctx.DrawEllipse(null, thin, new Point(top.Left + hr * 1.6, 0), hr, hr);
                break;
            }
            case FloorplanSymbols.XrayTube:
            {
                // Tube housing with the collimator below it and the central-ray cross-hair.
                var housing = new Rect(x0, y0, w, h * 0.48);
                ctx.DrawRectangle(fill, pen, housing, h * 0.2, h * 0.2);
                ctx.DrawLine(thin, new Point(x0 + w * 0.15, y0 + h * 0.24), new Point(x1 - w * 0.15, y0 + h * 0.24));
                var s = Math.Min(w * 0.42, h * 0.62);
                var coll = new Rect(-s / 2, y1 - s, s, s);
                ctx.DrawRectangle(fill, pen, coll, 2, 2);
                var cc = coll.Center;
                ctx.DrawLine(thin, new Point(cc.X - s * 0.3, cc.Y), new Point(cc.X + s * 0.3, cc.Y));
                ctx.DrawLine(thin, new Point(cc.X, cc.Y - s * 0.3), new Point(cc.X, cc.Y + s * 0.3));
                ctx.DrawEllipse(null, thin, cc, s * 0.12, s * 0.12);
                break;
            }
            case FloorplanSymbols.CtGantry:
            {
                ctx.DrawRectangle(fill, pen, b, h * 0.2, h * 0.2);
                var br = h * 0.34;
                ctx.DrawEllipse(null, pen, new Point(0, 0), br, br);
                ctx.DrawEllipse(null, thin, new Point(0, 0), br * 0.78, br * 0.78);
                ctx.DrawLine(dashed, new Point(0, y0), new Point(0, y1));
                break;
            }
            case FloorplanSymbols.CtCouch:
            case FloorplanSymbols.ImagingTable:
            case FloorplanSymbols.RfTable:
            {
                ctx.DrawRectangle(fill, pen, b, 4, 4);
                var top = b.Deflate(new Thickness(w * 0.03, h * 0.12));
                ctx.DrawRectangle(null, thin, top, 3, 3);
                var hr = Math.Min(top.Height * 0.3, w * 0.05);
                ctx.DrawEllipse(null, thin, new Point(top.Left + hr * 1.6, 0), hr, hr);
                if (kind == FloorplanSymbols.RfTable)
                    ctx.DrawLine(dashed, new Point(top.Left, 0), new Point(top.Right, 0));
                break;
            }
            case FloorplanSymbols.MobileCArm:
            case FloorplanSymbols.MiniCArm:
            case FloorplanSymbols.FixedCArm:
            {
                var heavy = new Pen(pen.Brush, pen.Thickness * 2.2);
                var fixedArm = kind == FloorplanSymbols.FixedCArm;
                var rx = w * (fixedArm ? 0.3 : 0.22);
                var cx = x0 + w * (fixedArm ? 0.66 : 0.7);
                var top = new Point(cx, y0 + h * 0.08);
                var bottom = new Point(cx, y1 - h * 0.08);
                if (fixedArm)
                {
                    var br = Math.Min(w, h) * 0.16;
                    ctx.DrawEllipse(fill, pen, new Point(x0 + w * 0.22, 0), br, br);
                    ctx.DrawLine(pen, new Point(x0 + w * 0.22 + br, 0), new Point(cx - rx, 0));
                }
                else
                {
                    ctx.DrawRectangle(fill, pen, new Rect(x0, y0 + h * 0.15, w * 0.36, h * 0.7), 3, 3);
                    ctx.DrawLine(pen, new Point(x0 + w * 0.36, 0), new Point(cx - rx, 0));
                }
                ctx.DrawGeometry(null, heavy, Arc(bottom, top, new Size(rx, (bottom.Y - top.Y) / 2)));
                var ew = w * 0.12;
                ctx.DrawRectangle(fill, pen, new Rect(cx - ew / 2, top.Y - h * 0.06, ew, h * 0.12), 2, 2);
                ctx.DrawRectangle(fill, pen, new Rect(cx - ew / 2, bottom.Y - h * 0.06, ew, h * 0.12), 2, 2);
                break;
            }
            case FloorplanSymbols.RollingShield:
            {
                ctx.DrawRectangle(fill, new Pen(pen.Brush, pen.Thickness * 1.8), b, 1.5, 1.5);
                var wr = Math.Max(1.5, h * 0.2);
                ctx.DrawEllipse(fill, thin, new Point(x0 + w * 0.1, 0), wr, wr);
                ctx.DrawEllipse(fill, thin, new Point(x1 - w * 0.1, 0), wr, wr);
                break;
            }
            case FloorplanSymbols.CeilingShield:
                ctx.DrawRectangle(null, dashed, b);
                ctx.DrawLine(thin, new Point(x0, 0), new Point(x1, 0));
                break;
            case FloorplanSymbols.SpectCamera:
            {
                ctx.DrawRectangle(fill, pen, b, h * 0.12, h * 0.12);
                var br = h * 0.3;
                ctx.DrawEllipse(null, pen, new Point(0, 0), br, br);
                ctx.DrawRectangle(fill, pen, new Rect(x0 + w * 0.08, -h * 0.3, w * 0.12, h * 0.6), 2, 2);
                ctx.DrawRectangle(fill, pen, new Rect(x1 - w * 0.2, -h * 0.3, w * 0.12, h * 0.6), 2, 2);
                ctx.DrawLine(dashed, new Point(0, y0), new Point(0, y1));
                break;
            }
            case FloorplanSymbols.PetCtGantry:
            {
                ctx.DrawRectangle(fill, pen, b, h * 0.15, h * 0.15);
                var br = h * 0.27;
                ctx.DrawEllipse(null, pen, new Point(0, 0), br, br);
                ctx.DrawEllipse(null, thin, new Point(0, 0), br * 0.8, br * 0.8);
                ctx.DrawLine(thin, new Point(x0 + w * 0.5 + w * 0.12, y0 + h * 0.05), new Point(x0 + w * 0.5 + w * 0.12, y1 - h * 0.05));
                ctx.DrawLine(thin, new Point(x0 + w * 0.5 - w * 0.12, y0 + h * 0.05), new Point(x0 + w * 0.5 - w * 0.12, y1 - h * 0.05));
                ctx.DrawLine(dashed, new Point(x0, 0), new Point(x1, 0));
                break;
            }
            case FloorplanSymbols.UptakeChair:
            {
                ctx.DrawRectangle(fill, pen, new Rect(x0 + w * 0.12, y0 + h * 0.22, w * 0.76, h * 0.78), w * 0.14, w * 0.14);
                ctx.DrawRectangle(fill, pen, new Rect(x0, y0, w, h * 0.2), h * 0.08, h * 0.08);
                ctx.DrawRectangle(fill, thin, new Rect(x0, y0 + h * 0.3, w * 0.1, h * 0.5), 2, 2);
                ctx.DrawRectangle(fill, thin, new Rect(x1 - w * 0.1, y0 + h * 0.3, w * 0.1, h * 0.5), 2, 2);
                break;
            }
            case FloorplanSymbols.DoseCalibrator:
            case FloorplanSymbols.ShieldedWaste:
            {
                ctx.DrawRectangle(fill, pen, b, 3, 3);
                var cr = Math.Min(w, h) * 0.38;
                ctx.DrawEllipse(null, pen, new Point(0, 0), cr, cr);
                ctx.DrawEllipse(null, thin, new Point(0, 0), cr * 0.5, cr * 0.5);
                break;
            }
            case FloorplanSymbols.LBlock:
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(x0, y0), true);
                    c.LineTo(new Point(x0 + w * 0.3, y0));
                    c.LineTo(new Point(x0 + w * 0.3, y1 - h * 0.3));
                    c.LineTo(new Point(x1, y1 - h * 0.3));
                    c.LineTo(new Point(x1, y1));
                    c.LineTo(new Point(x0, y1));
                    c.EndFigure(true);
                }

                ctx.DrawGeometry(fill, new Pen(pen.Brush, pen.Thickness * 1.5), g);
                break;
            }
            case FloorplanSymbols.FumeHood:
            {
                ctx.DrawRectangle(fill, pen, b, 2, 2);
                ctx.DrawRectangle(null, dashed, b.Deflate(new Thickness(w * 0.08, h * 0.12)));
                ctx.DrawLine(pen, new Point(x0, y1 - h * 0.1), new Point(x1, y1 - h * 0.1));
                break;
            }
            case FloorplanSymbols.SourceSafe:
            {
                ctx.DrawRectangle(fill, new Pen(pen.Brush, pen.Thickness * 1.5), b, 2, 2);
                ctx.DrawRectangle(null, thin, b.Deflate(new Thickness(w * 0.1, h * 0.12)), 2, 2);
                ctx.DrawLine(thin, new Point(x0, y1 - h * 0.12), new Point(x1, y1 - h * 0.12));
                var hr = Math.Min(w, h) * 0.07;
                ctx.DrawEllipse(null, thin, new Point(x1 - w * 0.22, 0), hr, hr);
                break;
            }
            case FloorplanSymbols.Monitor:
            {
                ctx.DrawRectangle(stroke, null, new Rect(x0, y0, w, h * 0.32), 2, 2);
                ctx.DrawRectangle(fill, thin, new Rect(-w * 0.06, y0 + h * 0.32, w * 0.12, h * 0.33));
                ctx.DrawRectangle(fill, pen, new Rect(-w * 0.22, y0 + h * 0.62, w * 0.44, h * 0.38), 3, 3);
                break;
            }
            case FloorplanSymbols.Keyboard:
            {
                ctx.DrawRectangle(fill, pen, b, 3, 3);
                var inner = b.Deflate(new Thickness(Math.Min(w, h) * 0.12));
                var cols = Math.Clamp((int)Math.Round(w / h * 4), 6, 16);
                const int rows = 4;
                for (var i = 1; i < rows; i++)
                {
                    var y = inner.Top + inner.Height * i / rows;
                    ctx.DrawLine(thin, new Point(inner.Left, y), new Point(inner.Right, y));
                }

                if (inner.Width / cols >= 2.5)
                    for (var j = 1; j < cols; j++)
                    {
                        var x = inner.Left + inner.Width * j / cols;
                        ctx.DrawLine(thin, new Point(x, inner.Top), new Point(x, inner.Bottom - inner.Height / rows));
                    }

                // Space bar
                ctx.DrawRectangle(null, thin, new Rect(inner.Left + inner.Width * 0.3, inner.Bottom - inner.Height / rows,
                    inner.Width * 0.4, inner.Height / rows));
                break;
            }
            case FloorplanSymbols.Desk:
                ctx.DrawRectangle(fill, pen, b, 2, 2);
                ctx.DrawLine(thin, new Point(x0 + w * 0.03, y1 - h * 0.1), new Point(x1 - w * 0.03, y1 - h * 0.1));
                break;

            case FloorplanSymbols.Cabinet:
                ctx.DrawRectangle(fill, pen, b);
                ctx.DrawLine(dashed, new Point(x0, y0), new Point(x1, y1 - h * 0.15));
                ctx.DrawLine(dashed, new Point(x1, y0), new Point(x0, y1 - h * 0.15));
                ctx.DrawLine(pen, new Point(x0, y1 - h * 0.15), new Point(x1, y1 - h * 0.15));
                ctx.DrawLine(thin, new Point(0, y1 - h * 0.15), new Point(0, y1));
                break;

            case FloorplanSymbols.Chair:
            {
                // Back rest at the top, seat and arms facing "front" (down).
                ctx.DrawRectangle(fill, pen, new Rect(x0 + w * 0.12, y0 + h * 0.22, w * 0.76, h * 0.78), w * 0.14, w * 0.14);
                ctx.DrawRectangle(fill, pen, new Rect(x0, y0, w, h * 0.2), h * 0.08, h * 0.08);
                ctx.DrawRectangle(fill, thin, new Rect(x0, y0 + h * 0.3, w * 0.1, h * 0.5), 2, 2);
                ctx.DrawRectangle(fill, thin, new Rect(x1 - w * 0.1, y0 + h * 0.3, w * 0.1, h * 0.5), 2, 2);
                break;
            }
            case FloorplanSymbols.Person:
            {
                // Seen from above: shoulders, head and a nose tick showing which way they face.
                ctx.DrawEllipse(fill, pen, new Point(0, 0), w / 2, h / 2);
                var r = Math.Min(h * 0.42, w * 0.25);
                ctx.DrawEllipse(stroke, null, new Point(0, 0), r, r);
                ctx.DrawLine(pen, new Point(0, r), new Point(0, r + h * 0.14));
                break;
            }
            default:
                ctx.DrawRectangle(fill, pen, b);
                break;
        }
    }

    private static void Jambs(DrawingContext ctx, Pen pen, double x0, double x1, double y)
    {
        ctx.DrawLine(pen, new Point(x0, y - 5), new Point(x0, y + 2));
        ctx.DrawLine(pen, new Point(x1, y - 5), new Point(x1, y + 2));
    }

    private static StreamGeometry Arc(Point from, Point to, Size radius)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(from, false);
        c.ArcTo(to, radius, 0, false, SweepDirection.Clockwise);
        c.EndFigure(false);
        return g;
    }

    private static void Caption(DrawingContext ctx, string text, Rect area, IBrush brush, double size)
    {
        var t = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), size, brush);
        if (t.Width > area.Width - 4 || t.Height > area.Height) return;
        ctx.DrawText(t, new Point(area.Center.X - t.Width / 2, area.Center.Y - t.Height / 2));
    }

    private static void DrawText(DrawingContext ctx, FloorplanItem item, Rect box, FloorplanView view, FloorplanPalette pal, IBrush brush)
    {
        if (item.Boxed)
            ctx.DrawRectangle(pal.LabelBackground, new Pen(brush, 1), box, 3, 3);

        var size = Math.Max(4, item.FontSize * view.Scale);
        var pad = FloorplanItem.TextPadding * item.FontSize * view.Scale;
        var t = new FormattedText(string.IsNullOrEmpty(item.Text) ? "Text" : item.Text!, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, item.Bold ? FontWeight.SemiBold : FontWeight.Normal),
            size, string.IsNullOrEmpty(item.Text) ? pal.TextMuted : brush)
        {
            // Wrap at the box width; never clip lines (font metrics round differently at each zoom).
            MaxTextWidth = Math.Max(1, box.Width - 2 * pad)
        };
        ctx.DrawText(t, new Point(box.Left + pad, box.Top + pad));
    }
}
