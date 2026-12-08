using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Text;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites.Formulas;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>One drawn series of a data chart: its label, style, colour, points and (for points+fit) the least-squares line.</summary>
internal sealed record ChartSeries(string Label, string Style, string Color, IReadOnlyList<(double X, double Y)> Points, (double Slope, double Intercept)? Fit);

/// <summary>One reference line of a data chart (a tick marker below the axis of a number line).</summary>
internal sealed record ChartReference(string Label, double Value, string Style);

/// <summary>What a data chart block draws, worked out from the session: the series and the reference lines that evaluated.</summary>
internal sealed record ChartPlot(string Kind, IReadOnlyList<ChartSeries> Series, IReadOnlyList<ChartReference> Lines)
{
    /// <summary>The fit labels, <c>y = mx + b</c> with four decimals, of the series drawn with a least-squares line.</summary>
    public IEnumerable<string> FitLabels => Series.Where(s => s.Fit is not null).Select(s => DataChartBlock.FitLabel(s.Fit!.Value));
}

/// <summary>
/// A chart of values from the test session (scatter, line, bar or number line), drawn as SVG in the layout's accent colour. Each
/// series and reference line is a suite formula over the session's page values; one that fails to evaluate is left out.
/// </summary>
internal sealed class DataChartBlock : IBlockRenderer
{
    private const string Ink = "#111113";
    private const string Grid = "#DDDDDD";
    private const double FontSize = 7;

    /// <summary>The block type "dataChart".</summary>
    public string Type => "dataChart";

    /// <summary>Draws the title, the chart, the fit labels and a legend.</summary>
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var plot = Plot(block, context);
        var height = (float)Math.Clamp(block.Num("height") ?? 160, 40, 600);
        var title = ReportTokens.Expand(block.Str("title") ?? string.Empty, context).Trim();
        void Body(IContainer body) => body.Column(col =>
        {
            col.Item().Height(height).Layers(layers =>
            {
                layers.PrimaryLayer().Svg(size => Svg(plot, block, size.Width, size.Height));
                var fits = plot.FitLabels.ToList();
                if (fits.Count > 0)
                    layers.Layer().AlignRight().PaddingTop(4).PaddingRight(10).Column(c =>
                    {
                        foreach (var fit in fits) c.Item().AlignRight().Text(fit).FontSize(7.5f).FontColor(Ink);
                    });
            });
            var legend = plot.Series.Where(s => s.Label.Length > 0).ToList();
            if (plot.Kind != "gauge" && (legend.Count > 1 || (legend.Count == 1 && plot.Kind != "numberLine" && (plot.Kind != "bar" || block.Flag("grouped")))))
                col.Item().PaddingTop(3).AlignCenter().Row(row =>
                {
                    row.Spacing(10);
                    foreach (var s in legend)
                        row.AutoItem().Row(entry =>
                        {
                            entry.AutoItem().PaddingTop(2).Width(7).Height(7).Background(s.Color);
                            entry.AutoItem().PaddingLeft(3).Text(s.Label).FontSize(7.5f).FontColor(ReportStyle.Muted);
                        });
                });
        });

        // The title, plot and legend never split across pages.
        var whole = container.EnsureSpace(height + (title.Length > 0 ? 18 : 0) + 18);
        if (title.Length == 0) Body(whole);
        else ReportStyle.Section(whole, title, Body);
    }

    /// <summary>The chart's series and lines, evaluated in the session's formula scope; failing ones are left out.</summary>
    internal static ChartPlot Plot(ReportBlock block, ReportContext context)
    {
        var kind = KindOf(block);
        FormulaScope scope;
        try { scope = ReportPageData.ChartScope(context); }
        catch (Exception ex)
        {
            LogService.Warn($"The data chart {block.Id} could not read the session values.", ex);
            return new ChartPlot(kind, Array.Empty<ChartSeries>(), Array.Empty<ChartReference>());
        }
        return Plot(block, scope, context.Layout.Styles.Accent);
    }

    /// <summary>The chart kind of a block: scatter unless it names line, bar, numberLine or gauge.</summary>
    internal static string KindOf(ReportBlock block) => block.Str("kind") is "line" or "bar" or "numberLine" or "gauge" ? block.Str("kind")! : "scatter";

    /// <summary>
    /// The chart's series and lines evaluated in a given formula scope (the report's, or the testing dialog's live one); failing
    /// formulas are left out. The first series takes <paramref name="accent"/>, the next ones lighter tints of it.
    /// </summary>
    internal static ChartPlot Plot(ReportBlock block, FormulaScope scope, string accent)
    {
        var kind = KindOf(block);
        IReadOnlyList<double> Eval(string? formula)
        {
            if (string.IsNullOrWhiteSpace(formula)) return Array.Empty<double>();
            try { return ReportPageData.Numbers(FormulaEvaluator.Evaluate(formula, scope)); }
            catch (Exception ex)
            {
                LogService.Warn($"A formula of the data chart {block.Id} could not be evaluated; leaving it out.", ex);
                return Array.Empty<double>();
            }
        }

        // A value written as "a ; b ; c" is one formula per point (chosen rows of a table); a part that fails leaves its point out.
        // When x and y are both lists of the same length a point is kept only if both of its parts have a value, so the pairs stay aligned.
        IReadOnlyList<double?> Values(string? formula)
        {
            if (!ReportDataLines.IsList(formula)) return Eval(formula).Select(v => (double?)v).ToList();
            return ReportDataLines.ListParts(formula).Select(part => Eval(part) is { Count: 1 } one ? (double?)one[0] : null).ToList();
        }

        var series = new List<ChartSeries>();
        foreach (var line in block.Strings("series"))
        {
            if (ReportDataLines.Series(line, kind) is not { } s) continue;
            var yv = Values(s.Y);
            IReadOnlyList<double?> xv = kind is "bar" or "numberLine" ? Array.Empty<double?>() : Values(s.X);
            if (yv.Count > 1 && xv.Count == yv.Count && (ReportDataLines.IsList(s.X) || ReportDataLines.IsList(s.Y)))
            {
                var kept = Enumerable.Range(0, yv.Count).Where(i => xv[i] is not null && yv[i] is not null).ToList();
                xv = kept.Select(i => xv[i]).ToList();
                yv = kept.Select(i => yv[i]).ToList();
            }

            var ys = yv.Where(v => v is not null).Select(v => v!.Value).ToList();
            if (ys.Count == 0) continue;
            List<(double, double)> points;
            // A bar or a number line marker keeps its part's position as x: a part that failed is a gap, so the bars after it stay
            // under their own categories.
            if (kind is "bar" or "numberLine") points = yv.Select((y, i) => (X: (double)i, Y: y)).Where(p => p.Y is not null).Select(p => (p.X, p.Y!.Value)).ToList();
            else
            {
                var xs = xv.Where(v => v is not null).Select(v => v!.Value).ToList();
                if (xs.Count == 0) continue;
                var n = xs.Count == 1 ? ys.Count : ys.Count == 1 ? xs.Count : Math.Min(xs.Count, ys.Count);
                points = Enumerable.Range(0, n).Select(i => (xs[xs.Count == 1 ? 0 : i], ys[ys.Count == 1 ? 0 : i])).ToList();
                if (kind == "line" || s.Style is "line" or "dashed") points = points.OrderBy(p => p.Item1).ToList();
            }

            var fit = s.Style == "points+fit" && kind != "bar" && kind != "numberLine" ? LeastSquares(points) : null;
            series.Add(new ChartSeries(s.Label, s.Style, Tint(accent, series.Count), points, fit));
        }

        var lines = new List<ChartReference>();
        foreach (var line in block.Strings("lines"))
        {
            if (ReportDataLines.Reference(line) is not { } r) continue;
            var values = Eval(r.Y);
            if (values.Count == 0) continue;
            lines.Add(new ChartReference(r.Label, values[0], r.Style));
        }
        return new ChartPlot(kind, series, lines);
    }

    /// <summary>How many positions a bar series spans: its last point's position + 1 (a failed part before it is a gap).</summary>
    internal static int Positions(ChartSeries series) => series.Points.Count == 0 ? 0 : (int)Math.Round(series.Points.Max(p => p.X)) + 1;

    /// <summary>The value of a bar series at a position (category), or null for a gap.</summary>
    internal static double? ValueAt(ChartSeries series, int position)
    {
        foreach (var p in series.Points)
            if ((int)Math.Round(p.X) == position) return p.Y;
        return null;
    }

    /// <summary>The categories of a grouped bar chart: the most positions of any series.</summary>
    internal static int Categories(ChartPlot plot) => plot.Series.Select(Positions).DefaultIfEmpty(0).Max();

    /// <summary>
    /// The slots of a bar chart that is not grouped, series after series: one per position, labelled with the series (and the position
    /// when it has more than one); a gap has a slot and a label but no bar.
    /// </summary>
    internal static List<(int Series, double? Value, string Label)> BarSlots(ChartPlot plot)
    {
        var slots = new List<(int, double?, string)>();
        for (var k = 0; k < plot.Series.Count; k++)
        {
            var s = plot.Series[k];
            var count = Positions(s);
            for (var i = 0; i < count; i++) slots.Add((k, ValueAt(s, i), count == 1 ? s.Label : $"{s.Label} {i + 1}"));
        }

        return slots;
    }

    /// <summary>The least-squares line through the points; null for fewer than two points or no spread in x.</summary>
    internal static (double Slope, double Intercept)? LeastSquares(IReadOnlyList<(double X, double Y)> points)
    {
        if (points.Count < 2) return null;
        var mx = points.Average(p => p.X);
        var my = points.Average(p => p.Y);
        var sxx = points.Sum(p => (p.X - mx) * (p.X - mx));
        if (sxx <= 0) return null;
        var slope = points.Sum(p => (p.X - mx) * (p.Y - my)) / sxx;
        return (slope, my - slope * mx);
    }

    /// <summary>The fit label as Excel's trendline prints it: <c>y = 0.3315x - 14.4230</c>.</summary>
    internal static string FitLabel((double Slope, double Intercept) fit)
    {
        var sign = fit.Intercept < 0 ? "-" : "+";
        return string.Create(CultureInfo.InvariantCulture, $"y = {fit.Slope:0.0000}x {sign} {Math.Abs(fit.Intercept):0.0000}");
    }

    /// <summary>The accent for the first series, lighter tints of it for the next ones.</summary>
    internal static string Tint(string accentHex, int index)
    {
        var hex = accentHex is { Length: 7 } && accentHex[0] == '#' ? accentHex : "#1F4E79";
        if (index == 0) return hex;
        var share = Math.Min(0.25 + 0.2 * (index - 1), 0.75);
        int Mix(int at) => (int)Math.Round(int.Parse(hex.Substring(at, 2), NumberStyles.HexNumber) * (1 - share) + 255 * share);
        return $"#{Mix(1):X2}{Mix(3):X2}{Mix(5):X2}";
    }

    // ------------------------------------------------------------------ drawing

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Esc(string text) => SecurityElement.Escape(text) ?? string.Empty;

    private static void Text(StringBuilder svg, double x, double y, string text, string anchor = "middle", string color = Ink, string? transform = null) =>
        svg.Append($"<text x=\"{N(x)}\" y=\"{N(y)}\" font-family=\"Lato, Arial, sans-serif\" font-size=\"{N(FontSize)}\" fill=\"{color}\" text-anchor=\"{anchor}\"")
            .Append(transform is null ? string.Empty : $" transform=\"{transform}\"").Append('>').Append(Esc(text)).Append("</text>");

    private static void Line(StringBuilder svg, double x1, double y1, double x2, double y2, string color, double width, bool dashed = false) =>
        // fill="none": Skia's SVG renderer otherwise draws the default black fill of a line as a hairline under the stroke.
        svg.Append($"<line x1=\"{N(x1)}\" y1=\"{N(y1)}\" x2=\"{N(x2)}\" y2=\"{N(y2)}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"{N(width)}\"")
            .Append(dashed ? " stroke-dasharray=\"4 3\"" : string.Empty).Append("/>");

    /// <summary>Round tick values covering [min, max]: about five steps of 1, 2 or 5 times a power of ten.</summary>
    internal static (double Min, double Max, double Step) NiceRange(double min, double max)
    {
        if (!double.IsFinite(min) || !double.IsFinite(max)) return (0, 1, 0.2);
        if (max - min < 1e-12)
        {
            var pad = Math.Abs(min) > 1e-12 ? Math.Abs(min) * 0.1 : 1;
            min -= pad;
            max += pad;
        }
        var raw = (max - min) / 5;
        var power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var step = new[] { 1, 2, 5, 10 }.Select(m => m * power).First(s => s >= raw - 1e-12);
        return (Math.Floor(min / step + 1e-9) * step, Math.Ceiling(max / step - 1e-9) * step, step);
    }

    /// <summary>The decimals that tell ticks <paramref name="step"/> apart: 0 for 1, 2, 5, 10; 1 for 0.5 and 0.2; 2 for 0.05...</summary>
    internal static int TickDecimals(double step) => Math.Clamp((int)Math.Ceiling(-Math.Log10(step) - 1e-9), 0, 6);

    private static string TickText(double value, double step)
    {
        if (Math.Abs(value) < step / 1e6) value = 0;
        return value.ToString("F" + TickDecimals(step), CultureInfo.InvariantCulture);
    }

    /// <summary>The tick values inside [lo, hi]: the multiples of a nice step, so every tick is distinct and round.</summary>
    internal static IReadOnlyList<double> Ticks(double lo, double hi) => Ticks(lo, hi, NiceRange(lo, hi).Step);

    /// <summary>The multiples of <paramref name="step"/> inside [lo, hi].</summary>
    internal static IReadOnlyList<double> Ticks(double lo, double hi, double step)
    {
        var ticks = new List<double>();
        for (var k = Math.Ceiling(lo / step - 1e-9); k * step <= hi + step * 1e-9 && ticks.Count < 50; k++)
            ticks.Add(Math.Round(k * step, TickDecimals(step) + 2));
        return ticks;
    }

    internal static string Svg(ChartPlot plot, ReportBlock block, double width, double height)
    {
        var svg = new StringBuilder();
        svg.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(width)}\" height=\"{N(height)}\" viewBox=\"0 0 {N(width)} {N(height)}\">");
        if (plot.Kind == "numberLine") NumberLine(svg, plot, width, height);
        else if (plot.Kind == "gauge") Gauge(svg, plot, block.Str("yLabel") ?? string.Empty, width, height);
        else Cartesian(svg, plot, block, width, height);
        svg.Append("</svg>");
        return svg.ToString();
    }

    private static void Cartesian(StringBuilder svg, ChartPlot plot, ReportBlock block, double width, double height)
    {
        var xLabel = block.Str("xLabel") ?? string.Empty;
        var yLabel = block.Str("yLabel") ?? string.Empty;
        var left = 34 + (yLabel.Length > 0 ? 12 : 0);
        var bottom = height - 16 - (xLabel.Length > 0 ? 12 : 0);
        const double top = 8;
        var right = width - 10;
        if (right - left < 20 || bottom - top < 20) return;

        var bar = plot.Kind == "bar";
        var points = plot.Series.SelectMany(s => s.Points).ToList();
        var yValues = points.Select(p => p.Y).Concat(plot.Lines.Select(l => l.Value)).ToList();
        if (bar) yValues.Add(0);
        var (yLo, yHi, yStep) = NiceRange(yValues.Count > 0 ? yValues.Min() : 0, yValues.Count > 0 ? yValues.Max() : 1);
        if (block.Num("yMin") is { } yMin) yLo = yMin;
        if (block.Num("yMax") is { } yMax) yHi = yMax;
        if (yHi - yLo < 1e-12) yHi = yLo + 1;
        var yTicks = Ticks(yLo, yHi);
        yStep = NiceRange(yLo, yHi).Step;
        double Y(double v) => bottom - (v - yLo) / (yHi - yLo) * (bottom - top);

        var grouped = bar && block.Flag("grouped");
        var bars = bar && !grouped ? BarSlots(plot) : null;
        double xLo = 0, xHi = 1, xStep = 0.2;
        if (!bar) (xLo, xHi, xStep) = XAxis(points.Select(p => p.X).ToList());
        double X(double v) => left + (v - xLo) / (xHi - xLo) * (right - left);

        // Grid, ticks and axes.
        foreach (var t in yTicks)
        {
            Line(svg, left, Y(t), right, Y(t), Grid, 0.5);
            Text(svg, left - 3, Y(t) + 2.5, TickText(t, yStep), "end");
        }
        if (!bar)
            foreach (var t in Ticks(xLo, xHi, xStep))
            {
                Line(svg, X(t), top, X(t), bottom, Grid, 0.5);
                Text(svg, X(t), bottom + 9, TickText(t, xStep));
            }
        Line(svg, left, bottom, right, bottom, Ink, 0.75);
        Line(svg, left, top, left, bottom, Ink, 0.75);
        if (xLabel.Length > 0) Text(svg, (left + right) / 2, height - 3, xLabel);
        if (yLabel.Length > 0) Text(svg, 8, (top + bottom) / 2, yLabel, transform: $"rotate(-90 8 {N((top + bottom) / 2)})");

        var clip = "plot-" + (string.IsNullOrEmpty(block.Id) ? "chart" : block.Id);
        // The clip leaves room for a whole point marker on the plot's edges.
        svg.Append($"<defs><clipPath id=\"{clip}\"><rect x=\"{N(left - MarkerRoom)}\" y=\"{N(top - MarkerRoom)}\" width=\"{N(right - left + 2 * MarkerRoom)}\" height=\"{N(bottom - top + 2 * MarkerRoom)}\"/></clipPath></defs><g clip-path=\"url(#{clip})\">");
        if (bars is { Count: > 0 })
        {
            var slot = (right - left) / bars.Count;
            var zero = Y(Math.Clamp(0, yLo, yHi));
            for (var i = 0; i < bars.Count; i++)
            {
                if (bars[i].Value is not { } value) continue;   // a gap: the slot stays empty
                var x = left + slot * i + slot * 0.15;
                var y = Math.Min(Y(value), zero);
                svg.Append($"<rect x=\"{N(x)}\" y=\"{N(y)}\" width=\"{N(slot * 0.7)}\" height=\"{N(Math.Abs(zero - Y(value)))}\" fill=\"{plot.Series[bars[i].Series].Color}\"/>");
            }
        }

        var categories = grouped ? Categories(plot) : 0;
        if (categories > 0)
        {
            // Grouped bars: one slot per category (point position), the series side by side in it, in series order.
            var slot = (right - left) / categories;
            var barWidth = slot * 0.8 / plot.Series.Count;
            var zero = Y(Math.Clamp(0, yLo, yHi));
            for (var c = 0; c < categories; c++)
                for (var k = 0; k < plot.Series.Count; k++)
                {
                    var s = plot.Series[k];
                    if (ValueAt(s, c) is not { } value) continue;
                    var x = left + slot * c + slot * 0.1 + barWidth * k;
                    svg.Append($"<rect x=\"{N(x)}\" y=\"{N(Math.Min(Y(value), zero))}\" width=\"{N(barWidth)}\" height=\"{N(Math.Abs(zero - Y(value)))}\" fill=\"{s.Color}\"/>");
                }
        }

        foreach (var s in plot.Series.Where(_ => !bar))
        {
            if (s.Style is "line" or "dashed" && s.Points.Count > 1)
            {
                var path = string.Join(" ", s.Points.Select((p, i) => (i == 0 ? "M" : "L") + N(X(p.X)) + " " + N(Y(p.Y))));
                svg.Append($"<path d=\"{path}\" fill=\"none\" stroke=\"{s.Color}\" stroke-width=\"1.5\"")
                    .Append(s.Style == "dashed" ? " stroke-dasharray=\"4 3\"" : string.Empty).Append("/>");
            }
            // Every series marks its points, joined or not.
            foreach (var p in s.Points)
                    svg.Append($"<circle cx=\"{N(X(p.X))}\" cy=\"{N(Y(p.Y))}\" r=\"2.6\" fill=\"{s.Color}\"/>");
            if (s.Fit is { } fit)
            {
                var x1 = s.Points.Min(p => p.X);
                var x2 = s.Points.Max(p => p.X);
                Line(svg, X(x1), Y(fit.Slope * x1 + fit.Intercept), X(x2), Y(fit.Slope * x2 + fit.Intercept), s.Color, 1, dashed: true);
            }
        }

        var placed = LineLabels(plot.Lines.Select(l => (Y(l.Value), l.Label)).ToList(), top, bottom);
        for (var i = 0; i < plot.Lines.Count; i++)
        {
            var l = plot.Lines[i];
            var color = l.Style == "dashed" ? ReportStyle.FailColor : ReportStyle.Muted;
            Line(svg, left, Y(l.Value), right, Y(l.Value), color, 1, l.Style == "dashed");
            if (l.Label.Length > 0)
                Text(svg, placed[i].AtRight ? right - 2 : left + 2, placed[i].Y, l.Label, placed[i].AtRight ? "end" : "start", color);
        }
        svg.Append("</g>");

        if (categories > 0)
        {
            var names = block.Strings("categories");
            var slot = (right - left) / categories;
            for (var c = 0; c < categories; c++)
                Text(svg, left + slot * (c + 0.5), bottom + 9, c < names.Count ? names[c] : (c + 1).ToString(CultureInfo.InvariantCulture));
        }

        if (bars is { Count: > 0 })
        {
            var slot = (right - left) / bars.Count;
            for (var i = 0; i < bars.Count; i++)
                Text(svg, left + slot * (i + 0.5), bottom + 9, bars[i].Label);
        }
    }

    /// <summary>How far past the plot area a point marker may draw, so a point on the axis range's end shows whole.</summary>
    private const double MarkerRoom = 4;

    /// <summary>
    /// The x axis range and tick step for the x values: a nice range, with a step of at least 1 when every x is a whole number (years,
    /// row numbers: no "2025.5" tick), widened by half a step on a side where a point sits on the end, so end points don't touch the edge.
    /// </summary>
    internal static (double Lo, double Hi, double Step) XAxis(IReadOnlyList<double> xs)
    {
        var (lo, hi, step) = NiceRange(xs.Count > 0 ? xs.Min() : 0, xs.Count > 0 ? xs.Max() : 1);
        if (xs.Count > 0 && xs.All(x => Math.Abs(x - Math.Round(x)) < 1e-9) && step < 1)
        {
            step = 1;
            lo = Math.Floor(lo);
            hi = Math.Ceiling(hi);
        }
        if (xs.Count == 0) return (lo, hi, step);
        if (xs.Min() - lo < step * 1e-6) lo -= step / 2;
        if (hi - xs.Max() < step * 1e-6) hi += step / 2;
        return (lo, hi, step);
    }

    /// <summary>
    /// Where each reference line's label goes: just above its line at the right end, else just below it, else above it at the left
    /// end, whichever first keeps clear of the labels placed before it (lines taken top to bottom) and inside the plot.
    /// </summary>
    internal static IReadOnlyList<(double Y, bool AtRight)> LineLabels(IReadOnlyList<(double Y, string Label)> lines, double top, double bottom)
    {
        const double height = FontSize + 1;
        var result = new (double Y, bool AtRight)[lines.Count];
        var taken = new List<(double Y, bool AtRight)>();
        foreach (var i in Enumerable.Range(0, lines.Count).OrderBy(i => lines[i].Y))
        {
            var y = lines[i].Y;
            var options = new[] { (y - 2, true), (y + height, true), (y - 2, false), (y + height, false) };
            var choice = options.FirstOrDefault(o => o.Item1 - height >= top - MarkerRoom && o.Item1 <= bottom + MarkerRoom
                && taken.All(t => t.AtRight != o.Item2 || Math.Abs(t.Y - o.Item1) >= height), options[0]);
            result[i] = choice;
            if (lines[i].Label.Length > 0) taken.Add(choice);
        }
        return result;
    }

    /// <summary>A number line value: at most two decimals.</summary>
    internal static string Short(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static void NumberLine(StringBuilder svg, ChartPlot plot, double width, double height)
    {
        const double left = 16;
        var right = width - 16;
        var axis = Math.Round(height * 0.55);
        var values = plot.Series.SelectMany(s => s.Points.Select(p => p.Y)).Concat(plot.Lines.Select(l => l.Value)).ToList();
        if (values.Count == 0 || right - left < 20) return;
        var lo = values.Min();
        var hi = values.Max();
        var pad = hi - lo > 1e-12 ? (hi - lo) * 0.12 : Math.Max(Math.Abs(lo) * 0.1, 1);
        lo -= pad;
        hi += pad;
        double X(double v) => left + (v - lo) / (hi - lo) * (right - left);

        Line(svg, left, axis, right, axis, Ink, 1);
        var markers = plot.Series.SelectMany(s => s.Points.Select(p => (Series: s, X: X(p.Y),
            Text: s.Label.Length > 0 ? $"{s.Label} {Short(p.Y)}" : Short(p.Y)))).ToList();
        var markerRows = LabelRows(markers.Select(m => (m.X, m.Text)).ToList());
        for (var i = 0; i < markers.Count; i++)
        {
            var (s, x, text) = markers[i];
            var labelY = axis - 12 - markerRows[i] * 11;
            Line(svg, x, axis, x, labelY + 2, s.Color, 0.75);
            svg.Append($"<circle cx=\"{N(x)}\" cy=\"{N(axis)}\" r=\"3.2\" fill=\"{s.Color}\"/>");
            Text(svg, x, labelY, text);
        }

        // The reference labels (Min, Balanced, Max) share one row below the axis; one drops a row only when two would overlap.
        var ticks = plot.Lines.Select(l => (Line: l, X: X(l.Value), Text: l.Label.Length > 0 ? $"{l.Label} {Short(l.Value)}" : Short(l.Value))).ToList();
        var tickRows = LabelRows(ticks.Select(t => (t.X, t.Text)).ToList());
        for (var i = 0; i < ticks.Count; i++)
        {
            var (l, x, text) = ticks[i];
            var color = l.Style == "dashed" ? ReportStyle.FailColor : ReportStyle.Muted;
            Line(svg, x, axis - 4, x, axis + 8, color, 1, l.Style == "dashed");
            Text(svg, x, axis + 17 + tickRows[i] * 10, text, color: color);
        }
    }

    /// <summary>
    /// The bands of a gauge, in order: each series is a band of a half dial from the previous band's end (0 for the first) to its x,
    /// as fractions of the last end, with its label and its value (y). Bands that do not move forward are left out.
    /// </summary>
    internal static IReadOnlyList<(double From, double To, string Label, double Value, int Series)> GaugeBands(ChartPlot plot)
    {
        var ends = plot.Series.Select((s, i) => (Series: i, s.Label, Point: s.Points.Count > 0 ? s.Points[0] : ((double, double)?)null))
            .Where(b => b.Point is { } p && p.Item1 > 0 && double.IsFinite(p.Item2)).ToList();
        var bands = new List<(double, double, string, double, int)>();
        if (ends.Count == 0) return bands;
        var max = ends.Max(b => b.Point!.Value.Item1);
        var from = 0.0;
        foreach (var (series, label, point) in ends)
        {
            var to = point!.Value.Item1 / max;
            if (to <= from) continue;
            bands.Add((from, to, label, point.Value.Item2, series));
            from = to;
        }
        return bands;
    }

    /// <summary>A point on the half dial of a gauge: fraction 0 is the left end, 1 the right end, over the top.</summary>
    internal static (double X, double Y) DialPoint(double cx, double cy, double radius, double fraction) =>
        (cx - radius * Math.Cos(Math.PI * fraction), cy - radius * Math.Sin(Math.PI * fraction));

    /// <summary>The label of a gauge band: its name and its value with the unit, e.g. "2 Gy: 12.5 min".</summary>
    internal static string GaugeLabel(string label, double value, string unit) =>
        (label.Length > 0 ? label + ": " : string.Empty) + value.ToString("0.#", CultureInfo.InvariantCulture) + (unit.Length > 0 ? " " + unit : string.Empty);

    /// <summary>
    /// A gauge: a half dial split into the series' bands (as the Excel's notification-value dials), each labelled outside the dial
    /// with its name and value.
    /// </summary>
    private static void Gauge(StringBuilder svg, ChartPlot plot, string unit, double width, double height)
    {
        var bands = GaugeBands(plot);
        if (bands.Count == 0) return;
        var cx = width / 2;
        var cy = height - 6;
        var outer = Math.Min(width / 2 - 70, height - 24);
        if (outer < 12) return;
        var inner = outer * 0.55;
        foreach (var (from, to, label, value, series) in bands)
        {
            var (ax, ay) = DialPoint(cx, cy, outer, from);
            var (bx, by) = DialPoint(cx, cy, outer, to);
            var (cx2, cy2) = DialPoint(cx, cy, inner, to);
            var (dx, dy) = DialPoint(cx, cy, inner, from);
            svg.Append($"<path d=\"M {N(ax)} {N(ay)} A {N(outer)} {N(outer)} 0 0 1 {N(bx)} {N(by)} L {N(cx2)} {N(cy2)} ")
                .Append($"A {N(inner)} {N(inner)} 0 0 0 {N(dx)} {N(dy)} Z\" fill=\"{plot.Series[series].Color}\" stroke=\"#FFFFFF\" stroke-width=\"1.5\"/>");
            var mid = (from + to) / 2;
            var (lx, ly) = DialPoint(cx, cy, outer + 6, mid);
            var anchor = mid < 0.4 ? "end" : mid > 0.6 ? "start" : "middle";
            Text(svg, lx, ly - (anchor == "middle" ? 2 : 0), GaugeLabel(label, value, unit), anchor);
        }
    }

    /// <summary>The estimated width of a label in points.</summary>
    private static double LabelWidth(string text) => text.Length * FontSize * 0.52;

    /// <summary>
    /// The row of each centred label: 0 for all of them, except that a label overlapping one already on row 0 drops to row 1
    /// (or stays on row 0 when row 1 is taken there too). Labels are placed left to right.
    /// </summary>
    internal static IReadOnlyList<int> LabelRows(IReadOnlyList<(double X, string Text)> labels)
    {
        var rows = new int[labels.Count];
        var rightEdge = new[] { double.NegativeInfinity, double.NegativeInfinity };
        foreach (var i in Enumerable.Range(0, labels.Count).OrderBy(i => labels[i].X))
        {
            var half = LabelWidth(labels[i].Text) / 2;
            var left = labels[i].X - half;
            var row = left >= rightEdge[0] + 4 ? 0 : left >= rightEdge[1] + 4 ? 1 : 0;
            rows[i] = row;
            rightEdge[row] = Math.Max(rightEdge[row], labels[i].X + half);
        }
        return rows;
    }
}
