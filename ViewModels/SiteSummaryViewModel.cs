using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Summarises test performance for every unit of one modality at a site, and compares the units with
/// each other: a table of each unit's average per test, the site average, and charts.
/// </summary>
public partial class SiteSummaryViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly IReadOnlyList<Units> _units;
    private List<ResultPoint> _results = new();
    private List<Units> _modalityUnits = new();

    public SiteSummaryViewModel(DialogManager dialog, Sites site, IReadOnlyList<Units> units, string? modality = null)
    {
        _dialog = dialog;
        Site = site;
        _units = units.Where(u => u.id is not null).ToList();
        ModalityOptions = Modalities.All.Where(m => _units.Any(u => Modalities.Is(u.Modality, m))).ToList();
        SelectedModality = ModalityOptions.FirstOrDefault(m => Modalities.Is(modality, m)) ?? ModalityOptions.FirstOrDefault();
        _ = new WeakThemeSubscription<SiteSummaryViewModel>(this, vm => vm.RedrawChartsForTheme());
    }

    /// <summary>
    /// Rebuilds the charts and the test key from the data already loaded: their colours are read from the theme when a chart is
    /// built, so a theme change would otherwise leave the old colours until the summary is opened again.
    /// </summary>
    public void RedrawChartsForTheme()
    {
        BuildTestChart(SelectedChartTest);
        BuildPassRates();
    }

    public Sites Site { get; }
    public string Title => $"{Site.Name}: unit performance";
    public string Subtitle => "Average results from completed tests for every unit of a modality at this site, compared with each other.";

    public IReadOnlyList<string> ModalityOptions { get; }
    public bool HasUnits => ModalityOptions.Count > 0;
    public bool HasNoUnits => !HasUnits;

    [ObservableProperty] private string? _selectedModality;

    /// <summary>Show each unit's latest result instead of its average over all tests.</summary>
    [ObservableProperty] private bool _showLatest;

    partial void OnSelectedModalityChanged(string? value) => Build();
    partial void OnShowLatestChanged(bool value) => BuildTable();

    [ObservableProperty] private IReadOnlyList<StatTile> _tiles = Array.Empty<StatTile>();
    [ObservableProperty] private FlatTreeDataGridSource<SiteSummaryRow>? _tableSource;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasResults), nameof(ShowNoResults))]
    private int _resultCount;

    public bool HasResults => ResultCount > 0;
    public bool ShowNoResults => HasUnits && !HasResults;

    [ObservableProperty] private IReadOnlyList<TestAverage> _chartTests = Array.Empty<TestAverage>();
    [ObservableProperty] private TestAverage? _selectedChartTest;

    [ObservableProperty] private ISeries[] _testSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _testXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _testYAxes = Array.Empty<Axis>();
    [ObservableProperty] private IReadOnlyList<ChartKey> _testKey = Array.Empty<ChartKey>();

    [ObservableProperty] private ISeries[] _passRateSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _passRateXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _passRateYAxes = Array.Empty<Axis>();

    private List<TestAverage> _siteTests = new();
    private Func<string, IReadOnlyList<string>>? _idsOf;

    private void Build()
    {
        _modalityUnits = _units.Where(u => Modalities.Is(u.Modality, SelectedModality ?? ""))
            .OrderBy(UnitName, StringComparer.CurrentCultureIgnoreCase).ToList();
        // A dialog has no banner: a failed read is logged (by Attempt) and the table and charts stay empty.
        var unitIds = _modalityUnits.Select(u => u.id!.Value).ToList();
        _results = new List<ResultPoint>();
        _ = Attempt(() => _results = TestManager.GetResults(unitIds), "Could not read the test results.");

        ResultCount = _results.Count;
        // The practice default release's suite for this modality joins renamed tests (previous ids) in every history.
        var selected = SelectedModality ?? "";
        _idsOf = PerformanceAveragesViewModel.PublishedIdsOf(m => Modalities.Is(m, selected));
        _siteTests = TestStatistics.Summarize(_results, _idsOf);

        var c = CultureInfo.CurrentCulture;
        var tested = _results.Select(r => r.UnitId).Distinct().Count();
        var last = _results.Count == 0 ? (DateTime?)null : _results.Max(r => r.Date);
        Tiles = new[]
        {
            new StatTile("Units", _modalityUnits.Count.ToString(c), $"{tested} with completed tests"),
            new StatTile("Test sessions", _results.Select(r => r.SessionId).Distinct().Count().ToString(c), _results.Any(r => r.IsImported) ? "Completed and imported, all years" : "Completed, all years"),
            new StatTile("Within limits", Percent(TestStatistics.PassRate(_results)), "All units, all tests"),
            new StatTile("Last tested", last?.ToString("d", c) ?? "—", "Most recent test at this site"),
            DueTile(c)
        };

        BuildTable();
        ChartTests = _siteTests.Where(t => t.IsNumeric).ToList();
        SelectedChartTest = ChartTests.FirstOrDefault();
        BuildPassRates();
    }

    /// <summary>The next due date among this modality's units, with how many are overdue or due soon.</summary>
    private StatTile DueTile(CultureInfo c)
    {
        var schedule = new List<DueItem>();
        if (Attempt(() => schedule = TestSchedule.GetSchedule(_modalityUnits, new[] { Site }, DateTime.Today).ToList(),
                "Could not work out the due dates.") is not null)
            return new StatTile("Next due", "—", "Due dates unavailable");

        var overdue = schedule.Count(i => i.IsOverdue);
        var soon = schedule.Count(i => i.IsDueSoon);
        var next = schedule.Where(i => i.NextDue is not null).Select(i => i.NextDue!.Value).DefaultIfEmpty().Min();
        var value = schedule.Any(i => i.State == DueState.NeverTested) ? "Now"
            : next == default ? "—" : next.ToString("d", c);
        return new StatTile("Next due", value, $"{overdue} overdue · {soon} due in {TestSchedule.DueSoonDays} days");
    }

    /// <summary>One row per test: limits, the site average, then each unit's average (or latest) result.</summary>
    private void BuildTable()
    {
        var perUnit = _modalityUnits.Select(u =>
            TestStatistics.Summarize(_results.Where(r => r.UnitId == u.id), _idsOf).ToDictionary(t => t.TestId, StringComparer.OrdinalIgnoreCase)).ToList();

        var rows = _siteTests.Select(t => new SiteSummaryRow(t,
            perUnit.Select(d => d.TryGetValue(t.TestId, out var a) ? Cell(a) : "—").ToArray())).ToList();

        var source = new FlatTreeDataGridSource<SiteSummaryRow>(rows)
            .WithReadOnlyText("Test", r => r.Test.TestName)
            .WithTextColumn("Limits", r => r.Test.LimitText, o => { o.CanUserResize = true; o.IsReadOnly = true; })
            .WithTextColumn("Site average", r => r.SiteValue, o => { o.CanUserResize = true; o.IsReadOnly = true; })
            .WithTextColumn("Within limits", r => r.Test.PassRateText, o => { o.CanUserResize = true; o.IsReadOnly = true; });
        for (var i = 0; i < _modalityUnits.Count; i++)
        {
            var index = i;
            source = source.WithTextColumn(UnitName(_modalityUnits[i]), r => r.UnitValues[index],
                o => { o.CanUserResize = true; o.IsReadOnly = true; });
        }

        TableSource = source;
    }

    private string Cell(TestAverage a)
    {
        if (ShowLatest)
            return a.Latest.Value is { } v ? $"{TestFormat.Number(v, a.Decimals)} ({a.Latest.Status})" : a.Latest.Status;
        return a.IsNumeric ? (a.HasPassRate ? $"{a.MeanText} ({a.PassRateText})" : a.MeanText) : a.PassRateText;
    }

    partial void OnSelectedChartTestChanged(TestAverage? value) => BuildTestChart(value);

    /// <summary>Each unit's average for one test side by side, with the limits.</summary>
    private void BuildTestChart(TestAverage? test)
    {
        TestSeries = Array.Empty<ISeries>();
        TestKey = Array.Empty<ChartKey>();
        if (test is null || _modalityUnits.Count == 0) return;

        var ids = _idsOf?.Invoke(test.TestId) ?? new[] { test.TestId };
        var means = _modalityUnits.Select(u =>
        {
            var values = _results.Where(r => r.UnitId == u.id && ids.Contains(r.TestId, StringComparer.OrdinalIgnoreCase) && r.Value is not null &&
                                             r.Status is TestStatus.Pass or TestStatus.Fail or TestStatus.Recorded)
                .Select(r => r.Value!.Value).ToList();
            return values.Count == 0 ? (double?)null : Math.Round(values.Average(), test.Decimals + 1);
        }).ToList();

        var series = new List<ISeries> { ChartStyle.Columns("Average", means) };
        var key = new List<ChartKey> { new("Unit average", ChartStyle.Primary) };
        ChartStyle.AddLimits(series, key, test.LimitMin, test.LimitMax, _modalityUnits.Count);
        TestSeries = series.ToArray();
        TestKey = key;
        TestXAxes = new[] { ChartStyle.Axis(_modalityUnits.Select(u => ChartStyle.ShortName(UnitName(u), 22)).ToArray()) };
        TestYAxes = new[] { ChartStyle.Axis() };
    }

    /// <summary>Share of each unit's results within limits.</summary>
    private void BuildPassRates()
    {
        PassRateSeries = Array.Empty<ISeries>();
        if (_modalityUnits.Count == 0) return;
        var rates = _modalityUnits.Select(u => TestStatistics.PassRate(_results.Where(r => r.UnitId == u.id)) is { } p
            ? (double?)Math.Round(p * 100, 1)
            : null).Reverse().ToList();
        PassRateSeries = new ISeries[] { ChartStyle.Rows("Within limits", rates) };
        PassRateYAxes = new[] { ChartStyle.Axis(_modalityUnits.Select(u => ChartStyle.ShortName(UnitName(u), 22)).Reverse().ToArray()) };
        var x = ChartStyle.Axis(labeler: v => v.ToString("0", CultureInfo.CurrentCulture) + " %");
        x.MinLimit = 0;
        x.MaxLimit = 100;
        PassRateXAxes = new[] { x };
    }

    /// <summary>How a unit is named in the table and charts: its local ID or room, then make and model.</summary>
    public static string UnitName(Units u)
    {
        var label = ExportService.UnitLabel(u);
        var where = !string.IsNullOrWhiteSpace(u.LocalID) ? u.LocalID : !string.IsNullOrWhiteSpace(u.Room) ? $"Room {u.Room}" : u.SerialNumber;
        return string.IsNullOrWhiteSpace(where) ? label : $"{where} · {label}";
    }

    private static string Percent(double? rate) =>
        rate is { } r ? (r * 100).ToString("0", CultureInfo.CurrentCulture) + " %" : "—";

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}

/// <summary>A row of the site summary table.</summary>
public sealed record SiteSummaryRow(TestAverage Test, string[] UnitValues)
{
    public string SiteValue => Test.IsNumeric ? $"{Test.MeanText} ± {Test.StandardDeviationText}" : "—";
}
