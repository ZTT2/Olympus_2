using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Controls;

/// <summary>The brushes a <see cref="MathNode"/> tree is drawn with, one per <see cref="MathHue"/>.</summary>
public sealed class MathPalette
{
    /// <summary>Plain text, operators and every rule (fraction bars, radicals, brackets, braces).</summary>
    public required IBrush Foreground { get; init; }
    public required IBrush Input { get; init; }
    public required IBrush Test { get; init; }
    public required IBrush Unit { get; init; }
    public required IBrush Const { get; init; }
    public required IBrush Error { get; init; }

    /// <summary>For printouts and PDFs: all black except the error colour.</summary>
    public static MathPalette Print { get; } = new()
    {
        Foreground = Brushes.Black,
        Input = Brushes.Black,
        Test = Brushes.Black,
        Unit = Brushes.Black,
        Const = Brushes.Black,
        // Same value as ErrorColor in the Light set of Styles/Theme.axaml (prints on white).
        Error = new ImmutableSolidColorBrush(Color.FromUInt32(0xFFC0393C)),
    };

    internal IBrush For(MathHue hue) => hue switch
    {
        MathHue.Input => Input,
        MathHue.Test => Test,
        MathHue.Unit => Unit,
        MathHue.Const => Const,
        MathHue.Error => Error,
        _ => Foreground,
    };
}

/// <summary>
/// Lays out and draws the typesetter's <see cref="MathNode"/> tree with Avalonia's
/// <see cref="DrawingContext"/> and <see cref="FormattedText"/> (formula guide §3). Sizes are in
/// device-independent pixels; a measured box includes a 1 px margin on every side so antialiased
/// edges are not clipped, and <see cref="Draw"/>'s origin is the top-left corner of that box.
/// </summary>
public static class MathRenderer
{
    // ----- spacing constants (multiples of the current font size unless stated) -----
    private const double Margin = 1;              // px around the whole formula
    private const double Axis = 0.35;             // maths axis above the baseline
    private const double FractionScale = 0.8;     // numerator / denominator size
    private const double FractionGap = 0.15;      // between the bar and numerator / denominator
    private const double FractionMinGap = 2;      // px: the fraction gap never shrinks below this
    private const double FractionBar = 1;         // px
    private const double FractionPad = 0.12;      // bar overhang each side
    private const double ScriptScale = 0.7;
    private const double SubShift = 0.25;
    private const double SupShift = 0.45;
    private const double ScriptGap = 0.06;        // between base and script
    private const double ScriptMinSeparation = 0.1;
    private const double RadicalSign = 0.6;       // width of the √ sign
    private const double RadicalGap = 0.05;       // between radicand top and overbar
    private const double RadicalBar = 1.5;        // px overbar thickness
    private const double RadicalIndexScale = 0.6;
    private const double BracketWidth = 0.4;      // stretched bracket (incl. side space)
    private const double BracketMargin = 0.08;    // stretched bracket beyond its content
    private const double OverlineGap = 0.12;      // between the content and the bar
    private const double OverlineClearance = 0.08; // above the bar, inside the overline's box
    private const double OverlineBar = 1;         // px
    private const double BigOperatorScale = 1.6;
    private const double LimitScale = 0.7;
    private const double LimitGap = 0.1;
    private const double BigOperatorBodyGap = 0.15;
    private const double BigOperatorInkTop = 0.73; // cap height of the operator glyph (in its own size)
    private const double CasesBrace = 0.55;       // brace column (incl. space after)
    private const double CasesRowGap = 0.4;
    private const double CasesColumnGap = 1.0;
    private const double BinarySpace = 0.22;      // each side of + − × · ∧ ∨
    private const double RelationSpace = 0.28;    // each side of = ≠ < ≤ > ≥
    private const double MinSize = 4;             // px: scripts of scripts never shrink below this

    private const string BinaryOperators = "+−-×·∧∨";
    private const string Relations = "=≠<≤>≥";

    private static readonly Typeface Regular = new(FontFamily.Default);
    private static readonly Typeface Italic = new(FontFamily.Default, FontStyle.Italic);

    private readonly record struct Box(double Width, double Ascent, double Descent)
    {
        public double Height => Ascent + Descent;
    }

    private sealed class SizeCache
    {
        public readonly Dictionary<double, Box> Boxes = new();
    }

    // Layout boxes per node instance (reference identity, so equal records never share an entry).
    private static readonly ConditionalWeakTable<MathNode, SizeCache> Cache = new();

    // ===================== public API =====================

    /// <summary>
    /// The size of <paramref name="node"/> at <paramref name="fontSize"/>, including a 1 px margin.
    /// Never throws: a node that cannot be measured comes back as an empty size.
    /// </summary>
    public static Size Measure(MathNode node, double fontSize)
    {
        if (node is null) return new Size(0, 0);
        try
        {
            var box = Layout(node, Clamp(fontSize));
            return new Size(Math.Ceiling(box.Width + 2 * Margin), Math.Ceiling(box.Height + 2 * Margin));
        }
        catch (Exception)
        {
            return new Size(0, 0);
        }
    }

    /// <summary>
    /// Draws <paramref name="node"/> with the top-left corner of its measured box at
    /// <paramref name="origin"/>. Callers that must not fail (controls' <c>Render</c>) catch around it.
    /// </summary>
    public static void Draw(DrawingContext ctx, MathNode node, Point origin, double fontSize, MathPalette palette)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(palette);
        var size = Clamp(fontSize);
        var box = Layout(node, size);
        Paint(ctx, node, origin.X + Margin, origin.Y + Margin + box.Ascent, size, palette);
    }

    /// <summary>
    /// Renders <paramref name="node"/> in the <see cref="MathPalette.Print"/> colours on a white
    /// background (for PDF reports via QuestPDF) and returns PNG bytes. <paramref name="scale"/> is
    /// pixels per device-independent pixel. Must be called on the UI thread (Avalonia's
    /// <see cref="RenderTargetBitmap"/> requirement); throws <see cref="InvalidOperationException"/> otherwise.
    /// </summary>
    public static byte[] RenderPng(MathNode node, double fontSize, double scale = 3)
    {
        Dispatcher.UIThread.VerifyAccess();
        ArgumentNullException.ThrowIfNull(node);
        if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0) scale = 1;
        var size = Measure(node, fontSize);
        var width = Math.Max(1, (int)Math.Ceiling(Math.Max(size.Width, 1) * scale));
        var height = Math.Max(1, (int)Math.Ceiling(Math.Max(size.Height, 1) * scale));

        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        using (var ctx = bitmap.CreateDrawingContext())
        {
            ctx.FillRectangle(Brushes.White, new Rect(0, 0, width, height));
            using (ctx.PushTransform(Matrix.CreateScale(scale, scale)))
            {
                try
                {
                    Draw(ctx, node, new Point(0, 0), fontSize, MathPalette.Print);
                }
                catch (Exception)
                {
                    // Leave the image blank rather than fail the report.
                }
            }
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions
        {
            CompressionLevel = System.IO.Compression.CompressionLevel.Optimal
        });
        return stream.ToArray();
    }

    // ===================== layout =====================

    // A usable font size: 14 for nonsense (NaN, infinite, zero or negative), never below MinSize.
    private static double Clamp(double fontSize) =>
        double.IsNaN(fontSize) || double.IsInfinity(fontSize) || fontSize <= 0 ? 14 : Math.Max(MinSize, fontSize);

    private static double Scaled(double size, double factor) => Math.Max(MinSize, size * factor);

    private static Box Layout(MathNode node, double size)
    {
        var cache = Cache.GetValue(node, _ => new SizeCache());
        lock (cache)
        {
            if (cache.Boxes.TryGetValue(size, out var cached)) return cached;
        }

        var box = Compute(node, size);
        lock (cache)
        {
            cache.Boxes[size] = box;
        }
        return box;
    }

    private static Box Compute(MathNode node, double size) => node switch
    {
        MathText t => TextMetrics(t.Text, t.Style, size),
        MathRow r => RowBox(r, size),
        MathFraction f => FractionBox(f, size),
        MathScripts s => ScriptsBox(s, size),
        MathRadical r => RadicalMetrics(r, size).Box,
        MathBracket b => BracketMetrics(b, size).Box,
        MathOverline o => OverlineBox(o, size),
        MathBigOperator o => BigOperatorMetrics(o, size).Box,
        MathCases c => CasesMetrics(c, size).Box,
        _ => new Box(0, 0, 0),
    };

    private static FormattedText Text(string text, MathStyle style, double size, IBrush? brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            style == MathStyle.Italic ? Italic : Regular, size, brush);

    private static Box TextMetrics(string text, MathStyle style, double size)
    {
        var ft = Text(text, style, size, null);
        return new Box(ft.WidthIncludingTrailingWhitespace, ft.Baseline, Math.Max(0, ft.Height - ft.Baseline));
    }

    // Space each side of a binary operator or relation inside a row (none for a leading sign).
    private static double OperatorSpace(MathNode item, int index, double size)
    {
        if (index == 0 || item is not MathText { Style: MathStyle.Operator, Text: { Length: 1 } text }) return 0;
        if (Relations.Contains(text[0])) return size * RelationSpace;
        if (BinaryOperators.Contains(text[0])) return size * BinarySpace;
        return 0;
    }

    private static Box RowBox(MathRow row, double size)
    {
        double width = 0, ascent = 0, descent = 0;
        for (var i = 0; i < row.Items.Count; i++)
        {
            var item = row.Items[i];
            var box = Layout(item, size);
            width += box.Width + 2 * OperatorSpace(item, i, size);
            ascent = Math.Max(ascent, box.Ascent);
            descent = Math.Max(descent, box.Descent);
        }
        return new Box(width, ascent, descent);
    }

    private static Box FractionBox(MathFraction f, double size)
    {
        var fs = Scaled(size, FractionScale);
        var num = Layout(f.Numerator, fs);
        var den = Layout(f.Denominator, fs);
        var axis = size * Axis;
        var gap = FractionGapFor(size);
        var width = Math.Max(num.Width, den.Width) + 2 * size * FractionPad;
        var ascent = axis + FractionBar / 2 + gap + num.Height;
        var descent = Math.Max(0, den.Height + gap + FractionBar / 2 - axis);
        return new Box(width, ascent, descent);
    }

    private static double FractionGapFor(double size) => Math.Max(FractionMinGap, size * FractionGap);

    private readonly record struct ScriptsLayout(Box Base, Box Sub, Box Sup, double SubShift, double SupShift, double ScriptX);

    private static ScriptsLayout ScriptsMetrics(MathScripts s, double size)
    {
        var ss = Scaled(size, ScriptScale);
        var b = Layout(s.Base, size);
        var sub = s.Sub is null ? default : Layout(s.Sub, ss);
        var sup = s.Sup is null ? default : Layout(s.Sup, ss);
        var textBase = s.Base is MathText;

        var supShift = size * SupShift;
        var subShift = size * SubShift;
        if (!textBase)
        {
            supShift = Math.Max(supShift, b.Ascent - 0.5 * sup.Ascent);
            subShift = Math.Max(subShift, b.Descent);
        }
        if (s.Sub is not null && s.Sup is not null)
        {
            var separation = (supShift - sup.Descent) - (sub.Ascent - subShift);
            var wanted = size * ScriptMinSeparation;
            if (separation < wanted) subShift += wanted - separation;
        }
        return new ScriptsLayout(b, sub, sup, subShift, supShift, b.Width + size * ScriptGap);
    }

    private static Box ScriptsBox(MathScripts s, double size)
    {
        var m = ScriptsMetrics(s, size);
        var width = m.ScriptX + Math.Max(m.Sub.Width, m.Sup.Width);
        var ascent = s.Sup is null ? m.Base.Ascent : Math.Max(m.Base.Ascent, m.SupShift + m.Sup.Ascent);
        var descent = s.Sub is null ? m.Base.Descent : Math.Max(m.Base.Descent, m.SubShift + m.Sub.Descent);
        return new Box(width, ascent, descent);
    }

    private readonly record struct RadicalLayout(Box Box, Box Inner, Box Index, double Lead, double Top,
        double Bottom, double IndexBaseline);

    private static RadicalLayout RadicalMetrics(MathRadical r, double size)
    {
        var inner = Layout(r.Radicand, size);
        var sign = size * RadicalSign;
        var top = inner.Ascent + size * RadicalGap + RadicalBar;   // top of the overbar, above the baseline
        var bottom = Math.Max(inner.Descent, size * 0.1);           // foot of the sign, below the baseline
        var index = default(Box);
        double lead = 0, indexBaseline = 0;
        if (r.Index is not null)
        {
            index = Layout(r.Index, Scaled(size, RadicalIndexScale));
            var tick = -bottom + (top + bottom) * 0.5;              // the sign's small tick, above the baseline
            indexBaseline = tick + size * 0.1 + index.Descent;
            lead = Math.Max(0, index.Width - sign * 0.5);
        }
        var width = lead + sign + size * 0.08 + inner.Width + size * 0.08;
        var ascent = Math.Max(top + 0.5, r.Index is null ? 0 : indexBaseline + index.Ascent);
        return new RadicalLayout(new Box(width, ascent, bottom + 0.5), inner, index, lead, top, bottom, indexBaseline);
    }

    private readonly record struct BracketLayout(Box Box, Box Inner, bool Stretched, double OpenWidth, double CloseWidth);

    private static BracketLayout BracketMetrics(MathBracket b, double size)
    {
        var inner = Layout(b.Inner, size);
        var open = b.Open.Length == 0 ? default : TextMetrics(b.Open, MathStyle.Upright, size);
        var close = b.Close.Length == 0 ? default : TextMetrics(b.Close, MathStyle.Upright, size);
        var glyph = TextMetrics("(", MathStyle.Upright, size);

        // Glyph brackets while the content is about one line tall (a script may poke out a little).
        if (inner.Height <= glyph.Height * 1.35 && inner.Ascent <= glyph.Ascent * 1.25)
        {
            var box = new Box(open.Width + inner.Width + close.Width,
                Math.Max(inner.Ascent, Math.Max(open.Ascent, close.Ascent)),
                Math.Max(inner.Descent, Math.Max(open.Descent, close.Descent)));
            return new BracketLayout(box, inner, false, open.Width, close.Width);
        }

        // Stretched: symmetric about the maths axis, covering the content plus a margin.
        var axis = size * Axis;
        var half = Math.Max(inner.Ascent + size * BracketMargin - axis, inner.Descent + size * BracketMargin + axis);
        var openW = b.Open.Length == 0 ? 0 : size * BracketWidth;
        var closeW = b.Close.Length == 0 ? 0 : size * BracketWidth;
        return new BracketLayout(new Box(openW + inner.Width + closeW, axis + half, Math.Max(0, half - axis)),
            inner, true, openW, closeW);
    }

    private static Box OverlineBox(MathOverline o, double size)
    {
        var inner = Layout(o.Inner, size);
        return new Box(inner.Width, inner.Ascent + size * OverlineGap + OverlineBar + size * OverlineClearance, inner.Descent);
    }

    private readonly record struct BigOperatorLayout(Box Box, Box Below, Box Above, Box Body, double SymbolWidth,
        double Column, double GlyphOffset, double SymbolTop, double SymbolBottom);

    private static BigOperatorLayout BigOperatorMetrics(MathBigOperator o, double size)
    {
        var bs = size * BigOperatorScale;
        var ls = Scaled(size, LimitScale);
        var symbol = TextMetrics(o.Symbol, MathStyle.Upright, bs);
        // Glyph baseline below the main baseline so the glyph's ink is centred on the maths axis.
        var glyphOffset = bs * BigOperatorInkTop / 2 - size * Axis;
        var symbolTop = bs * BigOperatorInkTop - glyphOffset;
        var symbolBottom = Math.Max(0, glyphOffset);
        var below = o.Below is null ? default : Layout(o.Below, ls);
        var above = o.Above is null ? default : Layout(o.Above, ls);
        var body = Layout(o.Body, size);
        var column = Math.Max(symbol.Width, Math.Max(below.Width, above.Width));
        var gap = size * LimitGap;

        var ascent = Math.Max(body.Ascent, symbolTop);
        if (o.Above is not null) ascent = Math.Max(ascent, symbolTop + gap + above.Height);
        var descent = Math.Max(body.Descent, symbolBottom);
        if (o.Below is not null) descent = Math.Max(descent, symbolBottom + gap + below.Height);

        var box = new Box(column + size * BigOperatorBodyGap + body.Width, ascent, descent);
        return new BigOperatorLayout(box, below, above, body, symbol.Width, column, glyphOffset, symbolTop, symbolBottom);
    }

    private readonly record struct CasesLayout(Box Box, Box[] Values, Box[] Conditions, double ValueWidth);

    private static CasesLayout CasesMetrics(MathCases c, double size)
    {
        var n = c.Rows.Count;
        var values = new Box[n];
        var conditions = new Box[n];
        double valueWidth = 0, conditionWidth = 0, total = 0;
        for (var i = 0; i < n; i++)
        {
            values[i] = Layout(c.Rows[i].Value, size);
            var condition = c.Rows[i].Condition;
            conditions[i] = condition is null ? default : Layout(condition, size);
            valueWidth = Math.Max(valueWidth, values[i].Width);
            conditionWidth = Math.Max(conditionWidth, conditions[i].Width);
            total += Math.Max(values[i].Ascent, conditions[i].Ascent) + Math.Max(values[i].Descent, conditions[i].Descent);
        }
        if (n > 1) total += (n - 1) * size * CasesRowGap;
        total = Math.Max(total, size);

        var axis = size * Axis;
        var width = size * CasesBrace + valueWidth + (conditionWidth > 0 ? size * CasesColumnGap + conditionWidth : 0);
        return new CasesLayout(new Box(width, axis + total / 2, Math.Max(0, total / 2 - axis)), values, conditions, valueWidth);
    }

    // ===================== painting =====================

    private static IPen Rule(IBrush brush, double thickness) =>
        new Pen(brush, thickness, null, PenLineCap.Round, PenLineJoin.Round);

    private static double Stroke(double size) => Math.Max(1, size * 0.07);

    private static void Polyline(DrawingContext ctx, IPen pen, params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(points[0], false);
            for (var i = 1; i < points.Length; i++) g.LineTo(points[i]);
            g.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, geometry);
    }

    private static void Paint(DrawingContext ctx, MathNode node, double x, double baseline, double size, MathPalette p)
    {
        switch (node)
        {
            case MathText t:
                PaintText(ctx, t.Text, t.Style, p.For(t.Hue), x, baseline, size);
                break;
            case MathRow r:
                for (var i = 0; i < r.Items.Count; i++)
                {
                    var item = r.Items[i];
                    var space = OperatorSpace(item, i, size);
                    x += space;
                    Paint(ctx, item, x, baseline, size, p);
                    x += Layout(item, size).Width + space;
                }
                break;
            case MathFraction f:
                PaintFraction(ctx, f, x, baseline, size, p);
                break;
            case MathScripts s:
                PaintScripts(ctx, s, x, baseline, size, p);
                break;
            case MathRadical r:
                PaintRadical(ctx, r, x, baseline, size, p);
                break;
            case MathBracket b:
                PaintBracket(ctx, b, x, baseline, size, p);
                break;
            case MathOverline o:
                PaintOverline(ctx, o, x, baseline, size, p);
                break;
            case MathBigOperator o:
                PaintBigOperator(ctx, o, x, baseline, size, p);
                break;
            case MathCases c:
                PaintCases(ctx, c, x, baseline, size, p);
                break;
        }
    }

    private static void PaintText(DrawingContext ctx, string text, MathStyle style, IBrush brush, double x,
        double baseline, double size)
    {
        if (text.Length == 0) return;
        var ft = Text(text, style, size, brush);
        ctx.DrawText(ft, new Point(x, baseline - ft.Baseline));
    }

    private static void PaintFraction(DrawingContext ctx, MathFraction f, double x, double baseline, double size, MathPalette p)
    {
        var fs = Scaled(size, FractionScale);
        var box = Layout(f, size);
        var num = Layout(f.Numerator, fs);
        var den = Layout(f.Denominator, fs);
        var barY = baseline - size * Axis;
        var gap = FractionGapFor(size);
        ctx.FillRectangle(p.Foreground, new Rect(x, barY - FractionBar / 2, box.Width, FractionBar));
        Paint(ctx, f.Numerator, x + (box.Width - num.Width) / 2, barY - FractionBar / 2 - gap - num.Descent, fs, p);
        Paint(ctx, f.Denominator, x + (box.Width - den.Width) / 2, barY + FractionBar / 2 + gap + den.Ascent, fs, p);
    }

    private static void PaintScripts(DrawingContext ctx, MathScripts s, double x, double baseline, double size, MathPalette p)
    {
        var m = ScriptsMetrics(s, size);
        var ss = Scaled(size, ScriptScale);
        Paint(ctx, s.Base, x, baseline, size, p);
        if (s.Sup is not null) Paint(ctx, s.Sup, x + m.ScriptX, baseline - m.SupShift, ss, p);
        if (s.Sub is not null) Paint(ctx, s.Sub, x + m.ScriptX, baseline + m.SubShift, ss, p);
    }

    private static void PaintRadical(DrawingContext ctx, MathRadical r, double x, double baseline, double size, MathPalette p)
    {
        var m = RadicalMetrics(r, size);
        var sign = size * RadicalSign;
        var x0 = x + m.Lead;
        var yBottom = baseline + m.Bottom;
        var yBar = baseline - m.Top + RadicalBar / 2;
        var h = yBottom - yBar;
        var barEnd = x0 + sign + size * 0.08 + m.Inner.Width + size * 0.08;

        Polyline(ctx, Rule(p.Foreground, Stroke(size)),
            new Point(x0, yBottom - h * 0.42),
            new Point(x0 + sign * 0.22, yBottom - h * 0.5),
            new Point(x0 + sign * 0.55, yBottom),
            new Point(x0 + sign, yBar));
        ctx.DrawLine(new Pen(p.Foreground, RadicalBar), new Point(x0 + sign, yBar), new Point(barEnd, yBar));

        if (r.Index is not null)
            Paint(ctx, r.Index, x0 + sign * 0.55 - m.Index.Width, baseline - m.IndexBaseline,
                Scaled(size, RadicalIndexScale), p);
        Paint(ctx, r.Radicand, x0 + sign + size * 0.08, baseline, size, p);
    }

    private static void PaintBracket(DrawingContext ctx, MathBracket b, double x, double baseline, double size, MathPalette p)
    {
        var m = BracketMetrics(b, size);
        if (!m.Stretched)
        {
            PaintText(ctx, b.Open, MathStyle.Upright, p.Foreground, x, baseline, size);
            Paint(ctx, b.Inner, x + m.OpenWidth, baseline, size, p);
            PaintText(ctx, b.Close, MathStyle.Upright, p.Foreground, x + m.OpenWidth + m.Inner.Width, baseline, size);
            return;
        }

        var top = baseline - m.Box.Ascent;
        var bottom = baseline + m.Box.Descent;
        if (b.Open.Length > 0) PaintStretched(ctx, b.Open, x, m.OpenWidth, top, bottom, size, p, opening: true);
        Paint(ctx, b.Inner, x + m.OpenWidth, baseline, size, p);
        if (b.Close.Length > 0)
            PaintStretched(ctx, b.Close, x + m.OpenWidth + m.Inner.Width, m.CloseWidth, top, bottom, size, p, opening: false);
    }

    private static void PaintStretched(DrawingContext ctx, string bracket, double x, double width, double top,
        double bottom, double size, MathPalette p, bool opening)
    {
        var pen = Rule(p.Foreground, Stroke(size));
        // Inner edge (towards the content) and outer edge of the drawn bracket.
        var near = opening ? x + width * 0.75 : x + width * 0.25;
        var far = opening ? x + width * 0.3 : x + width * 0.7;
        var mid = (top + bottom) / 2;
        var h = bottom - top;
        switch (bracket)
        {
            case "(":
            case ")":
            {
                var geometry = new StreamGeometry();
                using (var g = geometry.Open())
                {
                    g.BeginFigure(new Point(near, top), false);
                    var bulge = opening ? far - width * 0.15 : far + width * 0.15;
                    g.CubicBezierTo(new Point(bulge, top + h * 0.25), new Point(bulge, bottom - h * 0.25), new Point(near, bottom));
                    g.EndFigure(false);
                }
                ctx.DrawGeometry(null, pen, geometry);
                break;
            }
            case "|":
            case "‖":
                ctx.DrawLine(pen, new Point(x + width / 2, top), new Point(x + width / 2, bottom));
                break;
            case "[":
            case "]":
                Polyline(ctx, pen, new Point(near, top), new Point(far, top), new Point(far, bottom), new Point(near, bottom));
                break;
            case "⌊":
            case "⌋":
                Polyline(ctx, pen, new Point(far, top), new Point(far, bottom), new Point(near, bottom));
                break;
            case "⌈":
            case "⌉":
                Polyline(ctx, pen, new Point(near, top), new Point(far, top), new Point(far, bottom));
                break;
            case "{":
            case "}":
                Brace(ctx, pen, Math.Min(near, far), Math.Max(near, far), top, bottom, opening);
                break;
            default:
            {
                // Unknown bracket: the glyph, centred on the content.
                var ft = Text(bracket, MathStyle.Upright, size, p.Foreground);
                ctx.DrawText(ft, new Point(x + (width - ft.WidthIncludingTrailingWhitespace) / 2, mid - ft.Height / 2));
                break;
            }
        }
    }

    // A curly brace as a polyline; "opening" points left ({), otherwise right (}).
    private static void Brace(DrawingContext ctx, IPen pen, double left, double right, double top, double bottom, bool opening)
    {
        var mid = (top + bottom) / 2;
        var middle = (left + right) / 2;
        var curl = Math.Min((right - left) / 2, (bottom - top) * 0.1);
        var tip = opening ? left : right;
        var back = opening ? right : left;
        Polyline(ctx, pen,
            new Point(back, top),
            new Point(middle, top + curl),
            new Point(middle, mid - curl),
            new Point(tip, mid),
            new Point(middle, mid + curl),
            new Point(middle, bottom - curl),
            new Point(back, bottom));
    }

    private static void PaintOverline(DrawingContext ctx, MathOverline o, double x, double baseline, double size, MathPalette p)
    {
        var inner = Layout(o.Inner, size);
        ctx.FillRectangle(p.Foreground,
            new Rect(x, baseline - inner.Ascent - size * OverlineGap - OverlineBar, inner.Width, OverlineBar));
        Paint(ctx, o.Inner, x, baseline, size, p);
    }

    private static void PaintBigOperator(DrawingContext ctx, MathBigOperator o, double x, double baseline, double size, MathPalette p)
    {
        var m = BigOperatorMetrics(o, size);
        var ls = Scaled(size, LimitScale);
        var gap = size * LimitGap;
        PaintText(ctx, o.Symbol, MathStyle.Upright, p.Foreground, x + (m.Column - m.SymbolWidth) / 2,
            baseline + m.GlyphOffset, size * BigOperatorScale);
        if (o.Above is not null)
            Paint(ctx, o.Above, x + (m.Column - m.Above.Width) / 2, baseline - m.SymbolTop - gap - m.Above.Descent, ls, p);
        if (o.Below is not null)
            Paint(ctx, o.Below, x + (m.Column - m.Below.Width) / 2, baseline + m.SymbolBottom + gap + m.Below.Ascent, ls, p);
        Paint(ctx, o.Body, x + m.Column + size * BigOperatorBodyGap, baseline, size, p);
    }

    private static void PaintCases(DrawingContext ctx, MathCases c, double x, double baseline, double size, MathPalette p)
    {
        var m = CasesMetrics(c, size);
        var top = baseline - m.Box.Ascent;
        var bottom = baseline + m.Box.Descent;
        Brace(ctx, Rule(p.Foreground, Stroke(size)), x + size * 0.05, x + size * 0.4, top, bottom, opening: true);

        var y = top;
        var valueX = x + size * CasesBrace;
        var conditionX = valueX + m.ValueWidth + size * CasesColumnGap;
        for (var i = 0; i < c.Rows.Count; i++)
        {
            var ascent = Math.Max(m.Values[i].Ascent, m.Conditions[i].Ascent);
            var descent = Math.Max(m.Values[i].Descent, m.Conditions[i].Descent);
            var rowBaseline = y + ascent;
            Paint(ctx, c.Rows[i].Value, valueX, rowBaseline, size, p);
            var condition = c.Rows[i].Condition;
            if (condition is not null) Paint(ctx, condition, conditionX, rowBaseline, size, p);
            y += ascent + descent + size * CasesRowGap;
        }
    }
}
