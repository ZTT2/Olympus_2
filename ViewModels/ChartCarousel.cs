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
/// A panel that shows one <see cref="DashboardChart"/> at a time and steps through them with its arrows (the Client
/// Dashboard's charts). Draws pies, columns, rows and lines the way the Dashboard's chart carousel does, with the theme's
/// ChartSeries colours.
/// </summary>
public sealed partial class ChartCarousel : ObservableObject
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

    public string Title => Current?.Title ?? string.Empty;
    public string Note => Current?.Note ?? string.Empty;

    /// <summary>"2 of 8", beside the arrows.</summary>
    public string Position => Charts.Count == 0 ? string.Empty : $"{Index + 1} of {Charts.Count}";

    public bool CanStep => Charts.Count > 1;
    public bool HasData => Current?.HasData == true;
    public string EmptyText => Current?.EmptyText ?? "Nothing to chart yet";
    public bool IsPie => HasData && Current!.Kind == DashboardChartKind.Pie;
    public bool IsAxes => HasData && Current!.Kind is DashboardChartKind.Columns or DashboardChartKind.Rows or DashboardChartKind.Line;

    public ISeries[] Series { get; private set; } = Array.Empty<ISeries>();
    public Axis[] XAxes { get; private set; } = Array.Empty<Axis>();
    public Axis[] YAxes { get; private set; } = Array.Empty<Axis>();

    /// <summary>The legend of a pie chart: each slice with its colour and count.</summary>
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

    private static Axis CountAxis()
    {
        var axis = ChartStyle.Axis(labeler: v => v.ToString("0", CultureInfo.CurrentCulture));
        axis.MinLimit = 0;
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
            Legend = chart.Values.Select((v, i) => new ChartSlice(v.Name, v.Count, SliceColor(i))).ToList();
            var separate = Legend.Count(s => s.Count > 0) > 1;   // one slice: no outline (a stray line from the centre)
            Series = Legend.Select(s => (ISeries)new PieSeries<int>
            {
                Values = new[] { s.Count },
                Name = s.Name,
                Fill = new SolidColorPaint(SKColor.Parse(s.Color)),
                Stroke = separate ? new SolidColorPaint(SKColor.Parse(ChartStyle.Background)) { StrokeThickness = 2 } : null
            }).ToArray();
        }
        else if (chart is { HasData: true, Kind: DashboardChartKind.Columns or DashboardChartKind.Line })
        {
            var values = chart.Values.Select(v => (double?)v.Count);
            Series = new ISeries[]
            {
                chart.Kind == DashboardChartKind.Line
                    ? ChartStyle.Line(chart.Title, values, SliceColor(0))
                    : ChartStyle.Columns(chart.Title, values, SliceColor(0))
            };
            XAxes = new[] { ChartStyle.Axis(chart.Values.Select(v => v.Name).ToArray()) };
            YAxes = new[] { CountAxis() };
        }
        else if (chart is { HasData: true, Kind: DashboardChartKind.Rows })
        {
            var rows = chart.Values.Reverse().ToList();   // a row chart draws its first value at the bottom
            Series = new ISeries[] { ChartStyle.Rows(chart.Title, rows.Select(v => (double?)v.Count), SliceColor(0)) };
            XAxes = new[] { CountAxis() };
            YAxes = new[] { ChartStyle.Axis(rows.Select(v => ChartStyle.ShortName(v.Name, 28)).ToArray()) };
        }

        foreach (var name in new[]
                 {
                     nameof(Title), nameof(Note), nameof(Position), nameof(HasData), nameof(EmptyText), nameof(IsPie), nameof(IsAxes),
                     nameof(Series), nameof(XAxes), nameof(YAxes), nameof(Legend), nameof(PreviousTip), nameof(NextTip)
                 })
            OnPropertyChanged(name);
    }
}
