using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Olympus_2.Models;
using Olympus_2.Services;
using SkiaSharp;

namespace Olympus_2.ViewModels;

/// <summary>
/// One named count of the chart shown, with its colour (drives both a pie chart and its legend), or one line of a line
/// chart with several lines and the overall value its legend shows (<see cref="Shown"/>).
/// </summary>
public sealed record ChartSlice(string Name, int Count, string Color)
{
    public IBrush Brush { get; } = Avalonia.Media.Brush.Parse(Color);

    /// <summary>The legend's value when it is not the count (a line's "4 d").</summary>
    public string? Shown { get; init; }

    /// <summary>The legend's value: <see cref="Shown"/>, else the count.</summary>
    public string CountText => Shown ?? Count.ToString(CultureInfo.CurrentCulture);
}

/// <summary>
/// A panel that shows one <see cref="DashboardChart"/> at a time and steps through them with its arrows, or jumps to one by
/// <see cref="GoToCommand"/> (the Dashboard's "Go to chart" list). Used by the Dashboard and the Client Dashboard. Draws pies,
/// columns, rows and lines with the theme's ChartSeries colours.
/// </summary>
/// <param name="placeholderTitle">The title before any chart is loaded.</param>
/// <param name="emptyText">The empty text before any chart is loaded (each chart has its own after).</param>
public sealed partial class ChartCarousel(string placeholderTitle = "", string emptyText = "Nothing to chart yet") : ObservableObject
{
    private static readonly string[] FallbackSliceColors =
        { "#E8E8E8", "#C6C6CA", "#A6A6AB", "#88888D", "#6C6C71", "#545458", "#404044", "#303034" };

    private static string SliceColor(int index)
    {
        var app = Avalonia.Application.Current;
        if (app != null
            && app.TryGetResource("ChartSeries" + (index % DashboardCharts.MaxSlices + 1), app.ActualThemeVariant, out var found)
            && found is ISolidColorBrush brush)
            return brush.Color.ToString();
        return FallbackSliceColors[index % DashboardCharts.MaxSlices];
    }

    /// <summary>The charts, in the order the arrows step through them.</summary>
    public IReadOnlyList<DashboardChart> Charts { get; private set; } = Array.Empty<DashboardChart>();

    [ObservableProperty] private int _index;
    partial void OnIndexChanged(int value) => Show();

    private DashboardChart? Current => Index >= 0 && Index < Charts.Count ? Charts[Index] : null;

    public string Title => Current?.Title ?? placeholderTitle;
    public string Note => Current?.Note ?? string.Empty;

    /// <summary>"2 of 8", beside the arrows.</summary>
    public string Position => Charts.Count == 0 ? string.Empty : $"{Index + 1} of {Charts.Count}";

    public bool CanStep => Charts.Count > 1;
    public bool HasData => Current?.HasData == true;
    public string EmptyText => Current?.EmptyText ?? emptyText;

    /// <summary>
    /// The chart titles, in carousel order (the Dashboard's "Go to chart" items). The list is replaced only when the titles
    /// change, so a dropdown bound to it keeps its state across refreshes.
    /// </summary>
    public IReadOnlyList<string> Titles { get; private set; } = Array.Empty<string>();

    /// <summary>Shows the chart at <paramref name="index"/>; an index out of range changes nothing.</summary>
    [RelayCommand]
    private void GoTo(int index)
    {
        if (index >= 0 && index < Charts.Count) Index = index;
    }

    /// <summary>The slices of <paramref name="chart"/> with the theme's colours, as its pie and legend draw them.</summary>
    public static IReadOnlyList<ChartSlice> Slices(DashboardChart chart) =>
        chart.Values.Select((v, i) => new ChartSlice(v.Name, v.Count, SliceColor(i))).ToList();

    public bool IsPie => HasData && Current!.Kind == DashboardChartKind.Pie;
    public bool IsAxes => HasData && Current!.Kind is DashboardChartKind.Columns or DashboardChartKind.Rows or DashboardChartKind.Line;

    /// <summary>A line chart with several lines: its legend (<see cref="Legend"/>) sits beside the chart.</summary>
    public bool HasLineLegend => IsAxes && Legend.Count > 0;

    public ISeries[] Series { get; private set; } = Array.Empty<ISeries>();
    public Axis[] XAxes { get; private set; } = Array.Empty<Axis>();
    public Axis[] YAxes { get; private set; } = Array.Empty<Axis>();

    /// <summary>The legend of a pie chart (each slice with its colour and count) or of a chart with several lines.</summary>
    public IReadOnlyList<ChartSlice> Legend { get; private set; } = Array.Empty<ChartSlice>();

    /// <summary>Tooltip and screen-reader name of the Previous arrow.</summary>
    public string PreviousTip => Charts.Count == 0 ? "Previous chart" : $"Previous chart: {Charts[(Index - 1 + Charts.Count) % Charts.Count].Title}";

    /// <summary>Tooltip and screen-reader name of the Next arrow.</summary>
    public string NextTip => Charts.Count == 0 ? "Next chart" : $"Next chart: {Charts[(Index + 1) % Charts.Count].Title}";

    /// <summary>Shows <paramref name="charts"/>, keeping the chart on screen when it is still there.</summary>
    public void Load(IReadOnlyList<DashboardChart> charts)
    {
        var title = Title;
        Charts = charts;
        if (!Titles.SequenceEqual(charts.Select(c => c.Title)))
        {
            Titles = charts.Select(c => c.Title).ToList();
            OnPropertyChanged(nameof(Titles));
        }

        var keep = charts.ToList().FindIndex(c => c.Title == title);
        var next = keep >= 0 ? keep : 0;
        if (next != Index) Index = next;   // raises Show through the property
        else Show();
        OnPropertyChanged(nameof(CanStep));
    }

    /// <summary>Rebuilds the chart shown: slice colours are read from the theme when they are built.</summary>
    public void Redraw() => Show();

    [RelayCommand]
    private void Next()
    {
        if (Charts.Count > 0) Index = (Index + 1) % Charts.Count;
    }

    [RelayCommand]
    private void Previous()
    {
        if (Charts.Count > 0) Index = (Index - 1 + Charts.Count) % Charts.Count;
    }

    /// <summary>The value axis from 0 to a nice number at or just above <paramref name="dataMax"/> (<see cref="NiceAxis"/>).</summary>
    private static Axis CountAxis(double dataMax)
    {
        var axis = ChartStyle.Axis(labeler: v => v.ToString("0", CultureInfo.CurrentCulture));
        axis.MinLimit = 0;
        axis.MaxLimit = NiceAxis.Max(dataMax);
        axis.MinStep = 1;
        return axis;
    }

    private void Show()
    {
        var chart = Current;
        Legend = Array.Empty<ChartSlice>();
        Series = Array.Empty<ISeries>();
        XAxes = Array.Empty<Axis>();
        YAxes = Array.Empty<Axis>();
        if (chart is { HasData: true, Kind: DashboardChartKind.Pie })
        {
            Legend = Slices(chart);
            var separate = Legend.Count(s => s.Count > 0) > 1;   // one slice: no outline (a stray line from the centre)
            Series = Legend.Select(s => (ISeries)new PieSeries<int>
            {
                Values = new[] { s.Count },
                Name = s.Name,
                Fill = new SolidColorPaint(SKColor.Parse(s.Color)),
                Stroke = separate ? new SolidColorPaint(SKColor.Parse(ChartStyle.Background)) { StrokeThickness = 2 } : null
            }).ToArray();
        }
        else if (chart is { HasData: true, Kind: DashboardChartKind.Line, Lines: { } lines })
        {
            // One line per measure, each with the overall value in the legend ("4 d"; "—" when it has none).
            Legend = lines.Select((l, i) => new ChartSlice(l.Name, l.Overall ?? 0, SliceColor(i))
            {
                Shown = l.Overall is { } overall ? $"{overall.ToString(CultureInfo.CurrentCulture)} d" : "—"
            }).ToList();
            Series = lines.Select((l, i) => (ISeries)ChartStyle.Line(l.Name, l.Values, SliceColor(i))).ToArray();
            XAxes = new[] { ChartStyle.Axis(chart.Values.Select(v => v.Name).ToArray()) };
            YAxes = new[] { CountAxis(lines.SelectMany(l => l.Values).Select(v => v ?? 0).DefaultIfEmpty(0).Max()) };
        }
        else if (chart is { HasData: true, Kind: DashboardChartKind.Columns or DashboardChartKind.Line })
        {
            var values = chart.Values.Select(v => (double?)v.Count);
            var series = new List<ISeries>
            {
                chart.Kind == DashboardChartKind.Line
                    ? ChartStyle.Line(chart.Title, values, SliceColor(0))
                    : ChartStyle.Columns(chart.Title, values, SliceColor(0))
            };
            // The same months a year earlier as a dashed ghost line (DSH.20), when the chart carries them.
            if (chart is { HasLastYear: true, LastYear: { } lastYear })
                series.Add(ChartStyle.Ghost("Same months last year", lastYear.Select(v => (double?)v)));
            Series = series.ToArray();
            XAxes = new[] { ChartStyle.Axis(chart.Values.Select(v => v.Name).ToArray()) };
            YAxes = new[] { CountAxis(chart.Values.Select(v => (double)v.Count).Concat(chart.HasLastYear ? chart.LastYear!.Select(v => (double)v) : [])
                .DefaultIfEmpty(0).Max()) };
        }
        else if (chart is { HasData: true, Kind: DashboardChartKind.Rows })
        {
            var rows = chart.Values.Reverse().ToList();   // a row chart draws its first value at the bottom
            Series = new ISeries[] { ChartStyle.Rows(chart.Title, rows.Select(v => (double?)v.Count), SliceColor(0)) };
            XAxes = new[] { CountAxis(chart.Values.Select(v => (double)v.Count).DefaultIfEmpty(0).Max()) };
            YAxes = new[] { ChartStyle.Axis(rows.Select(v => ChartStyle.ShortName(v.Name, 28)).ToArray()) };
        }

        foreach (var name in new[]
                 {
                     nameof(Title), nameof(Note), nameof(Position), nameof(HasData), nameof(EmptyText), nameof(IsPie), nameof(IsAxes),
                     nameof(Series), nameof(XAxes), nameof(YAxes), nameof(Legend), nameof(HasLineLegend), nameof(PreviousTip), nameof(NextTip)
                 })
            OnPropertyChanged(name);
    }
}
