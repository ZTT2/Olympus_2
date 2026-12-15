using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using LiveChartsCore;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A choice of the Results over time range picker.</summary>
/// <param name="Range">The range.</param>
/// <param name="Label">"Last 2 years", "Last 5 years" or "All".</param>
public sealed record HistoryRangeOption(HistoryRange Range, string Label)
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

// The Performance tab's Results over time chart: the range picker, control limits (mean ± 2 SD and ± 3 SD from the unit's own
// history, ControlLimits) with flagged results, and the Trending chip of the results list.
public partial class UnitTestingViewModel
{
    /// <summary>The range picker's choices: Last 2 years, Last 5 years, All.</summary>
    public IReadOnlyList<HistoryRangeOption> HistoryRanges { get; } =
        ControlLimits.Ranges.Select(r => new HistoryRangeOption(r, ControlLimits.LabelOf(r))).ToList();

    /// <summary>The span the chart shows; All by default. The control limits always come from every result.</summary>
    [ObservableProperty] private HistoryRangeOption? _selectedHistoryRange;

    /// <summary>The Control limits toggle: draws mean ± 2 SD and ± 3 SD and colours the results beyond them.</summary>
    [ObservableProperty] private bool _showControlLimits;

    /// <summary>Under the chart: "Need 5 results for control limits" when the toggle is on and there are fewer; else empty.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasControlLimitsNote))]
    private string _controlLimitsNote = string.Empty;

    public bool HasControlLimitsNote => ControlLimitsNote.Length > 0;

    /// <summary>The day "today" is for the range picker (tests set it).</summary>
    internal Func<DateTime> Today { get; set; } = () => DateTime.Today;

    partial void OnSelectedHistoryRangeChanged(HistoryRangeOption? value) => BuildHistory(SelectedChartTest);

    partial void OnShowControlLimitsChanged(bool value) => BuildHistory(SelectedChartTest);

    /// <summary>One test's results with a value, Pass, Fail or Recorded, oldest first, its previous ids joined.</summary>
    private List<ResultPoint> HistoryOf(string testId, IEnumerable<ResultPoint> results)
    {
        var ids = IdsOf?.Invoke(testId) ?? new[] { testId };
        return results.Where(r => ids.Contains(r.TestId, StringComparer.OrdinalIgnoreCase) && r.Value is not null &&
                                  r.Status is TestStatus.Pass or TestStatus.Fail or TestStatus.Recorded)
            .OrderBy(r => r.Date).ThenBy(r => r.SessionId).ToList();
    }

    /// <summary>The tests with <see cref="TestAverage.IsTrending"/> set from this unit's own history.</summary>
    private List<TestAverage> MarkTrending(List<TestAverage> tests, IReadOnlyList<ResultPoint> results) =>
        tests.Select(t => t.IsNumeric && ControlLimits.IsTrending(HistoryOf(t.TestId, results).Select(p => p.Value!.Value).ToList())
            ? t with { IsTrending = true }
            : t).ToList();

    private void BuildHistory(TestAverage? test)
    {
        HistorySeries = Array.Empty<ISeries>();
        HistoryKey = Array.Empty<ChartKey>();
        ControlLimitsNote = string.Empty;
        if (test is null) return;

        var all = HistoryOf(test.TestId, UnitResults);
        var start = ControlLimits.StartOf(SelectedHistoryRange?.Range ?? HistoryRange.All, Today());
        var points = start is { } from ? all.Where(p => p.Date.Date >= from).ToList() : all;
        if (points.Count == 0) return;

        var values = points.Select(p => p.Value).ToList();
        var series = new List<ISeries> { ChartStyle.Line("This unit", values) };
        var key = new List<ChartKey> { new("This unit", ChartStyle.Primary) };
        ChartStyle.AddLimits(series, key, test.LimitMin, test.LimitMax, points.Count);
        if (ShowControlLimits) AddControlLimits(series, key, all, points);
        AddImportedMarks(series, key, points.Select(p => (p.Value, p.ImportedText)).ToList());
        HistorySeries = series.ToArray();
        HistoryKey = key;
        HistoryXAxes = new[] { ChartStyle.Axis(points.Select(p => p.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture)).ToArray()) };
        HistoryYAxes = new[] { ChartStyle.Axis() };
    }

    /// <summary>
    /// Mean, ± 2 SD (warning colour) and ± 3 SD (error colour) from every result of the test, over the points shown, and the
    /// shown results beyond them as markers in the same colours. Too few results: only the note.
    /// </summary>
    private void AddControlLimits(List<ISeries> series, List<ChartKey> key, List<ResultPoint> all, List<ResultPoint> shown)
    {
        if (ControlLimits.Of(all.Select(p => p.Value!.Value).ToList()) is not { } band)
        {
            ControlLimitsNote = ControlLimits.NeedMoreText;
            return;
        }

        var count = shown.Count;
        series.Add(ChartStyle.LimitLine("Mean", band.Mean, count, ChartStyle.Secondary, 1));
        key.Add(new ChartKey("Mean", ChartStyle.Secondary, Dashed: true));
        if (!band.HasSpread) return;

        series.Add(ChartStyle.LimitLine("+2 SD", band.Upper2, count, ChartStyle.Warning, 1));
        series.Add(ChartStyle.LimitLine("−2 SD", band.Lower2, count, ChartStyle.Warning, 1));
        series.Add(ChartStyle.LimitLine("+3 SD", band.Upper3, count, ChartStyle.Error, 1));
        series.Add(ChartStyle.LimitLine("−3 SD", band.Lower3, count, ChartStyle.Error, 1));
        key.Add(new ChartKey("± 2 SD", ChartStyle.Warning, Dashed: true));
        key.Add(new ChartKey("± 3 SD", ChartStyle.Error, Dashed: true));

        var flags = shown.Select(p => ControlLimits.FlagOf(band, p.Value!.Value)).ToList();
        if (flags.Contains(ControlFlag.Beyond2Sd))
        {
            series.Add(ChartStyle.Markers("Beyond 2 SD", Flagged(shown, flags, ControlFlag.Beyond2Sd), ChartStyle.Warning));
            key.Add(new ChartKey("Beyond 2 SD", ChartStyle.Warning));
        }

        if (flags.Contains(ControlFlag.Beyond3Sd))
        {
            series.Add(ChartStyle.Markers("Beyond 3 SD", Flagged(shown, flags, ControlFlag.Beyond3Sd), ChartStyle.Error));
            key.Add(new ChartKey("Beyond 3 SD", ChartStyle.Error));
        }
    }

    private static IEnumerable<double?> Flagged(List<ResultPoint> shown, List<ControlFlag> flags, ControlFlag flag) =>
        shown.Select((p, i) => flags[i] == flag ? p.Value : null);
}
