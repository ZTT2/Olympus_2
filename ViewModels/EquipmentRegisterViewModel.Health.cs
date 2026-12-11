using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>One tile of the register health strip (EQM.15): a measure now, its six-month trend and the filter a click applies.</summary>
public sealed class RegisterHealthTile(string name, int now, IReadOnlyList<double> trend, string tone, string tip, IRelayCommand apply)
{
    public string Name { get; } = name;
    public int Now { get; } = now;
    public string NowText => Now.ToString(System.Globalization.CultureInfo.CurrentCulture);
    public IReadOnlyList<double> Trend { get; } = trend;
    public bool HasTrend => Trend.Count > 1;

    /// <summary>The tile's status tone (Bad, Warn, Neutral); a measure at 0 is Ok.</summary>
    public string Tone { get; } = tone;

    /// <summary>The sparkline's brush key for the tone.</summary>
    public string TrendBrush => Tone == StatusBadgeCell.Neutral ? "ChartSeries1" : MiniBar.BrushKey(Tone);

    public string Tip { get; } = tip;
    public IRelayCommand Apply { get; } = apply;
}

/// <summary>A legend entry: a name and its colour swatch (a one-part <see cref="MiniBar"/>).</summary>
public sealed record RegisterLegendItem(string Name, IReadOnlyList<BarPart> Swatch);

/// <summary>One month of the workload forecast (EQM.07): the bar's parts by group and the words beside it.</summary>
public sealed record RegisterForecastMonth(string MonthText, IReadOnlyList<BarPart> Parts, string Summary, double Hours);

/// <summary>
/// The register health strip (EQM.15) and the workload forecast (EQM.07, through the shared <see cref="DueForecast"/>). Both are
/// view options (on by default: the strip; off: the forecast) kept with the saved view.
/// </summary>
public sealed partial class EquipmentRegisterViewModel
{
    private IReadOnlyDictionary<int, IReadOnlyList<DateTime>> _testDates = new Dictionary<int, IReadOnlyList<DateTime>>();
    private IReadOnlyList<(DateTime Opened, DateTime? Resolved)> _followUpHistory = [];
    private IReadOnlyDictionary<string, double> _hoursByModality = new Dictionary<string, double>();

    /// <summary>Gives the register the history its strip, forecast and insights read (test dates, follow-ups, test lengths).</summary>
    public void UseHistory(IReadOnlyDictionary<int, IReadOnlyList<DateTime>> testDates, IReadOnlyList<(DateTime Opened, DateTime? Resolved)> followUps,
        IReadOnlyDictionary<string, double> hoursByModality)
    {
        _testDates = testDates;
        _followUpHistory = followUps;
        _hoursByModality = hoursByModality;
        UpdateHealth();
        UpdateForecast();
        UpdateInsights();
    }

    // ------------------------------------------------------------------ health strip (EQM.15)

    /// <summary>The strip is shown (View Options › Register health strip).</summary>
    [ObservableProperty] private bool _showHealthStrip = true;

    public ObservableCollection<RegisterHealthTile> HealthTiles { get; } = new();

    private void UpdateHealth()
    {
        if (_intervals is null)
        {
            HealthTiles.Clear();
            return;
        }

        var measures = FleetHealth.Build(_all.Select(r => r.Unit).ToList(), _intervals, _testDates, _followUpHistory, DateTime.Today);
        HealthTiles.Clear();
        foreach (var m in measures)
        {
            var (tone, tip, apply) = m.Name switch
            {
                FleetHealth.Overdue => (StatusBadgeCell.Bad, "Units overdue or never tested. Click to show them.", (Action)(() => ShowOnly(OverdueKey, null))),
                FleetHealth.DueSoon => (StatusBadgeCell.Warn, "Units due in the next 30 days. Click to show them.", () => ShowOnly(StatusKey, UnitStatusWord.DueSoon)),
                FleetHealth.NeverTested => (StatusBadgeCell.Bad, "Units never tested. Click to show them.", () => ShowOnly(StatusKey, UnitStatusWord.NeverTested)),
                FleetHealth.OutOfService => (StatusBadgeCell.Neutral, "Units out of service (no trend: earlier service status is not kept). Click to show them.",
                    () => ShowOnly(ServiceKey, UnitServiceStatus.OutOfService)),
                _ => (StatusBadgeCell.Warn, "Units with open follow-ups. Click to show them.", () => ShowOnly(FollowUpsKey, null))
            };
            if (m.Now == 0 && m.Name != FleetHealth.OutOfService) tone = StatusBadgeCell.Ok;
            HealthTiles.Add(new RegisterHealthTile(m.Name, m.Now, m.Trend.Select(v => (double)v).ToList(), tone,
                m.Trend.Count > 1 ? $"{tip} Six months ago: {m.Trend[0]}." : tip, new RelayCommand(apply)));
        }
    }

    /// <summary>A health tile's click: clears the filters, then turns on the one chip (a toggle, or a choice with its value).</summary>
    private void ShowOnly(string key, string? value)
    {
        Filters.ClearAll();
        if (Filters.Chip(key) is not { } chip) return;
        if (value is null) chip.IsActive = true;
        else chip.Choose(value);
        if (!IsListView) Filters.ViewMode = ListMode;
    }

    // ------------------------------------------------------------------ workload forecast (EQM.07)

    public const string ForecastByPhysicist = "By physicist", ForecastBySite = "By site";

    /// <summary>The forecast is shown above the list (View Options › Workload forecast); off by default.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsForecast))]
    private bool _showForecast;

    partial void OnShowForecastChanged(bool value) => UpdateForecast();

    /// <summary>The forecast panel is on screen: the option is on and the list (not the map or insights) is shown.</summary>
    public bool ShowsForecast => ShowForecast && IsListView;

    public IReadOnlyList<string> ForecastGroupings { get; } = [ForecastByPhysicist, ForecastBySite];

    [ObservableProperty] private string _forecastGrouping = ForecastByPhysicist;

    partial void OnForecastGroupingChanged(string value) => UpdateForecast();

    /// <summary>The next 12 months of the units the filters show: units due and estimated hours, split by physicist or site.</summary>
    public ObservableCollection<RegisterForecastMonth> ForecastMonths { get; } = new();

    /// <summary>The colour key under the bars: each group's name with its colour.</summary>
    public ObservableCollection<RegisterLegendItem> ForecastLegend { get; } = new();

    /// <summary>The month with the most hours ("Busiest: Mar 2027, 47 h"); empty with nothing due.</summary>
    [ObservableProperty] private string _forecastSummary = string.Empty;

    /// <summary>Estimated hours of one test of the unit: the mean of its modality's past tests, else the standard hours.</summary>
    private double HoursOf(DueItem item) =>
        Data.Modalities.Normalize(item.Unit.Modality) is { } m && _hoursByModality.TryGetValue(m, out var h) ? h : DueForecast.StandardHours(item.Unit.Modality);

    private void UpdateForecast()
    {
        if (!ShowForecast) return;
        var items = _shown.Where(r => r.Due is not null).Select(r => r.Due!).ToList();
        Func<DueItem, string> group = ForecastGrouping == ForecastBySite
            ? i => i.Unit.SiteID is { } id && _all.FirstOrDefault(r => r.SiteId == id) is { } row ? row.SiteName : GroupedRows.NoValue
            : i => PhysicistWorkload.PhysicistOf(i.Unit.Owner);
        var months = DueForecast.Build(items, group, DateTime.Today, 12, HoursOf);
        var groups = months.SelectMany(m => m.Shares).GroupBy(s => s.Group).OrderByDescending(g => g.Sum(s => s.Hours)).Select(g => g.Key).ToList();
        string Colour(string name) => "ChartSeries" + (groups.IndexOf(name) % 8 + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

        ForecastMonths.Clear();
        foreach (var month in months)
        {
            var summary = month.Units == 0 ? "Nothing due"
                : $"{month.Units.Plural("unit")}, {month.Hours:0} h: " + string.Join(", ", month.Shares.Take(4).Select(s => $"{s.Group} {s.Hours:0} h"))
                  + (month.Shares.Count > 4 ? ", …" : string.Empty);
            ForecastMonths.Add(new RegisterForecastMonth(month.MonthText, month.Shares.Select(s => new BarPart(s.Hours, Colour(s.Group))).ToList(), summary, month.Hours));
        }

        ForecastMax = months.Count == 0 ? 0 : months.Max(m => m.Hours);
        ForecastLegend.Clear();
        foreach (var name in groups.Take(8)) ForecastLegend.Add(new RegisterLegendItem(name, [new BarPart(1, Colour(name))]));
        var busiest = months.OrderByDescending(m => m.Hours).FirstOrDefault();
        ForecastSummary = busiest is null || busiest.Hours <= 0 ? "Nothing due in the next 12 months."
            : $"Busiest month: {busiest.MonthText}, {busiest.Hours:0} h ({busiest.Units.Plural("unit")}). Hours come from the length of past tests of each modality.";
    }

    /// <summary>The longest bar's hours (every month's bar is drawn against it).</summary>
    [ObservableProperty] private double _forecastMax;
}
