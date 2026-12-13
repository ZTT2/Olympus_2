using System;
using System.Collections.Generic;
using System.Linq;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using SkiaSharp;

namespace Olympus_2.Services;

/// <summary>A coloured key entry under a chart (the charts draw no legend of their own).</summary>
public sealed record ChartKey(string Name, string Color, bool Dashed = false)
{
    public Avalonia.Media.IBrush Brush { get; } = Avalonia.Media.Brush.Parse(Color);
}

/// <summary>
/// The look shared by every chart in Olympus: a palette read from the active theme's tokens (see
/// the chart tokens in Styles/Theme.axaml), dashed tolerance lines, and quiet axes.
/// </summary>
public static class ChartStyle
{
    /// <summary>
    /// A theme colour as "#AARRGGBB" text, read from the running app's resources for the current theme variant
    /// (so Nord, Aurora and Synthwave get their own colours). <paramref name="fallback"/> is used when there is
    /// no app (unit tests without a window), off the UI thread (report pictures) or the key holds no solid colour.
    /// </summary>
    public static string Token(string key, string fallback)
    {
        if (Avalonia.Application.Current is { } app && Avalonia.Threading.Dispatcher.UIThread.CheckAccess() &&
            app.TryGetResource(key, app.ActualThemeVariant, out var value))
        {
            if (value is Avalonia.Media.ISolidColorBrush brush) return Hex(brush.Color);
            if (value is Avalonia.Media.Color color) return Hex(color);
        }

        return fallback;
    }

    /// <summary>"#AARRGGBB" text; Avalonia's own ToString gives names such as "Black", which SkiaSharp cannot parse.</summary>
    private static string Hex(Avalonia.Media.Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    public static string Primary => Token("ForegroundColor", "#FFEDEDED");
    public static string Secondary => Token("MutedColor", "#FF7E7E84");
    public static string Limit => Token("ChartLimitColor", "#FFF0787B");
    public static string Grid => Token("BorderColor", "#FF333337");

    /// <summary>The theme's warning colour: results beyond 2 SD and the ± 2 SD control lines.</summary>
    public static string Warning => Token("WarningColor", "#FFC98A1E");

    /// <summary>The theme's error colour: results beyond 3 SD and the ± 3 SD control lines.</summary>
    public static string Error => Token("ErrorColor", "#FFE0686A");

    /// <summary>The card colour: hollow chart points and pie gaps use it so they blend into the card.</summary>
    public static string Background => Token("CardBackgroundColor", "#FF151516");

    private static readonly string[] PaletteFallback =
    {
        "#FF3E63DD", "#FFE54D2E", "#FF30A46C", "#FFF76B15", "#FF8E4EC6", "#FF12A594", "#FFD6409F", "#FF978365"
    };

    /// <summary>Distinct but calm colour for series <paramref name="index"/> (<c>ChartSeries1</c> to <c>ChartSeries8</c> of the theme), wrapping.</summary>
    public static string PaletteColor(int index)
    {
        var wrapped = ((index % PaletteFallback.Length) + PaletteFallback.Length) % PaletteFallback.Length;
        return Token($"ChartSeries{wrapped + 1}", PaletteFallback[wrapped]);
    }

    public static Axis Axis(string[]? labels = null, Func<double, string>? labeler = null)
    {
        var axis = new Axis
        {
            Labels = labels,
            LabelsPaint = new SolidColorPaint(SKColor.Parse(Secondary)),
            SeparatorsPaint = labels is null ? new SolidColorPaint(SKColor.Parse(Grid)) { StrokeThickness = 1 } : null,
            TextSize = 12
        };
        if (labeler is not null) axis.Labeler = labeler;
        if (labels is not null)
        {
            axis.MinStep = 1;              // label every category, not every other one
            axis.ForceStepToMin = true;
        }

        return axis;
    }

    public static LineSeries<double?> Line(string name, IEnumerable<double?> values, string? color = null, bool showPoints = true)
    {
        var c = SKColor.Parse(color ?? Primary);
        return new LineSeries<double?>
        {
            Name = name,
            Values = values.ToArray(),
            Fill = null,
            Stroke = new SolidColorPaint(c) { StrokeThickness = 3 },
            GeometrySize = showPoints ? 9 : 0,
            GeometryStroke = new SolidColorPaint(c) { StrokeThickness = 3 },
            GeometryFill = new SolidColorPaint(SKColor.Parse(Background)),
            LineSmoothness = 0
        };
    }

    /// <summary>
    /// A ghost line for comparison (the same months a year earlier, DSH.20): dashed, thin, in the muted colour, no points, drawn
    /// behind the chart's own series.
    /// </summary>
    public static LineSeries<double?> Ghost(string name, IEnumerable<double?> values) => new()
    {
        Name = name,
        Values = values.ToArray(),
        Fill = null,
        Stroke = new SolidColorPaint(SKColor.Parse(Secondary)) { StrokeThickness = 2, PathEffect = new DashEffect(new float[] { 6, 5 }) },
        GeometrySize = 0,
        LineSmoothness = 0,
        ZIndex = -1
    };

    /// <summary>A dashed horizontal tolerance line across <paramref name="count"/> points, in the limit colour unless <paramref name="color"/> is given.</summary>
    public static LineSeries<double?> LimitLine(string name, double value, int count, string? color = null, float thickness = 2) => new()
    {
        Name = name,
        Values = Enumerable.Repeat<double?>(value, Math.Max(count, 1)).ToArray(),
        Fill = null,
        Stroke = new SolidColorPaint(SKColor.Parse(color ?? Limit)) { StrokeThickness = thickness, PathEffect = new DashEffect(new float[] { 8, 6 }) },
        GeometrySize = 0,
        LineSmoothness = 0
    };

    /// <summary>Filled markers only, no line: a null value leaves its position empty (flagged results drawn over a line).</summary>
    public static LineSeries<double?> Markers(string name, IEnumerable<double?> values, string color)
    {
        var c = SKColor.Parse(color);
        return new LineSeries<double?>
        {
            Name = name,
            Values = values.ToArray(),
            Fill = null,
            Stroke = null,
            GeometrySize = 11,
            GeometryStroke = new SolidColorPaint(c) { StrokeThickness = 3 },
            GeometryFill = new SolidColorPaint(c),
            LineSmoothness = 0
        };
    }

    public static ColumnSeries<double?> Columns(string name, IEnumerable<double?> values, string? color = null) => new()
    {
        Name = name,
        Values = values.ToArray(),
        Fill = new SolidColorPaint(SKColor.Parse(color ?? Primary)),
        MaxBarWidth = 28
    };

    public static RowSeries<double?> Rows(string name, IEnumerable<double?> values, string? color = null) => new()
    {
        Name = name,
        Values = values.ToArray(),
        Fill = new SolidColorPaint(SKColor.Parse(color ?? Primary)),
        MaxBarWidth = 18
    };

    /// <summary>Upper and lower tolerance lines (where set) and their key entries.</summary>
    public static void AddLimits(List<ISeries> series, List<ChartKey> key, double? min, double? max, int count)
    {
        if (max is { } hi)
        {
            series.Add(LimitLine("Upper limit", hi, count));
            key.Add(new ChartKey(min is null ? "Limit" : "Upper limit", Limit, Dashed: true));
        }

        if (min is { } lo)
        {
            series.Add(LimitLine("Lower limit", lo, count));
            if (max is null) key.Add(new ChartKey("Limit", Limit, Dashed: true));
            else key[^1] = new ChartKey("Limits", Limit, Dashed: true);
        }
    }

    /// <summary>Axis label for a test: its name without the bracketed unit, shortened if very long.</summary>
    public static string ShortName(string name, int max = 30)
    {
        var cut = name.IndexOf('(');
        var shortName = (cut > 0 ? name[..cut] : name).Trim();
        return shortName.Length > max ? shortName[..(max - 1)].TrimEnd() + "…" : shortName;
    }
}
