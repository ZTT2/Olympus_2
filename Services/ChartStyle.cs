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
/// The look shared by every chart in Olympus: a neutral palette that matches the app in light and dark
/// themes, dashed red tolerance lines, and quiet axes.
/// </summary>
public static class ChartStyle
{
    public static bool IsLight =>
        Avalonia.Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light;

    public static string Primary => IsLight ? "#27272A" : "#E8E8E8";
    public static string Secondary => IsLight ? "#A1A1AA" : "#6C6C71";
    public const string Limit = "#E5484D";
    public const string Pass = "#30A46C";
    public const string Label = "#A1A1AA";
    public static string Grid => IsLight ? "#E4E4E7" : "#2A2A2E";
    private static string Background => IsLight ? "#FFFFFF" : "#151516";

    /// <summary>Distinct but calm colours for comparing several units.</summary>
    public static readonly IReadOnlyList<string> Palette = new[]
    {
        "#3E63DD", "#E54D2E", "#30A46C", "#F76B15", "#8E4EC6", "#12A594", "#D6409F", "#978365"
    };

    public static string PaletteColor(int index) => Palette[((index % Palette.Count) + Palette.Count) % Palette.Count];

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
