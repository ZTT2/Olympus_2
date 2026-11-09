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
    /// no app (unit tests without a window) or the key holds no solid colour.
    /// </summary>
    public static string Token(string key, string fallback)
    {
        if (Avalonia.Application.Current is { } app &&
            app.TryGetResource(key, app.ActualThemeVariant, out var value))
        {
            if (value is Avalonia.Media.ISolidColorBrush brush) return Hex(brush.Color);
            if (value is Avalonia.Media.Color color) return Hex(color);
        }

        return fallback;
    }

    /// <summary>"#AARRGGBB" text; Avalonia's own ToString gives names such as "Black", which SkiaSharp cannot parse.</summary>
    private static string Hex(Avalonia.Media.Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>A colour <paramref name="amount"/> (0 to 1) of the way from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static string Blend(string from, string to, double amount)
    {
        var a = Avalonia.Media.Color.Parse(from);
        var b = Avalonia.Media.Color.Parse(to);
        byte Mix(byte x, byte y) => (byte)Math.Round(x + (y - x) * amount);
        return Hex(Avalonia.Media.Color.FromArgb(Mix(a.A, b.A), Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B)));
    }

    public static string Primary => Token("ForegroundColor", "#FFEDEDED");
    public static string Secondary => Token("MutedColor", "#FF7E7E84");
    public static string Limit => Token("ChartLimitColor", "#FFF0787B");
    public static string Pass => Token("SuccessColor", "#FF3E9B6A");
    public static string Label => Token("MutedColor", "#FF7E7E84");
    public static string Grid => Token("BorderColor", "#FF2A2A2D");

    /// <summary>The card colour: hollow chart points and pie gaps use it so they blend into the card.</summary>
    public static string Background => Token("CardBackgroundColor", "#FF151516");

    private static readonly string[] PaletteFallback =
    {
        "#FF3E63DD", "#FFE54D2E", "#FF30A46C", "#FFF76B15", "#FF8E4EC6", "#FF12A594", "#FFD6409F", "#FF978365"
    };

    /// <summary>Distinct but calm colours for comparing several units (<c>ChartSeries1</c> to <c>ChartSeries8</c> of the theme).</summary>
    public static IReadOnlyList<string> Palette =>
        PaletteFallback.Select((fallback, i) => Token($"ChartSeries{i + 1}", fallback)).ToArray();

    public static string PaletteColor(int index) =>
        Token($"ChartSeries{(((index % PaletteFallback.Length) + PaletteFallback.Length) % PaletteFallback.Length) + 1}",
            PaletteFallback[((index % PaletteFallback.Length) + PaletteFallback.Length) % PaletteFallback.Length]);

    public static Axis Axis(string[]? labels = null, Func<double, string>? labeler = null)
    {
        var axis = new Axis
        {
            Labels = labels,
            LabelsPaint = new SolidColorPaint(SKColor.Parse(Label)),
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

    /// <summary>A dashed horizontal tolerance line across <paramref name="count"/> points.</summary>
    public static LineSeries<double?> LimitLine(string name, double value, int count) => new()
    {
        Name = name,
        Values = Enumerable.Repeat<double?>(value, Math.Max(count, 1)).ToArray(),
        Fill = null,
        Stroke = new SolidColorPaint(SKColor.Parse(Limit)) { StrokeThickness = 2, PathEffect = new DashEffect(new float[] { 8, 6 }) },
        GeometrySize = 0,
        LineSmoothness = 0
    };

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
