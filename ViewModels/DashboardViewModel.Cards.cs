using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Dashboard's cards (UI/UX wave 4): the account's layout (DSH-24: hide, show and order the chart cards with Customise),
/// the last visit's snapshot and the tiles' history (DSH-28, DSH-04, kept in <c>dashboard.json</c>), and a chart's detail
/// (DSH-10, DSH-11: full width, with a time range, the comparison with the period before, and a Chart / Table switch).
/// </summary>
public partial class DashboardViewModel
{
    /// <summary>The page reads again after this long on screen (DSH-28); the view runs the timer.</summary>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(10);

    private DashboardUserState _state = new();

    /// <summary>The last visit's tile counts, shown until this visit's read lands (DSH-28); null with none kept.</summary>
    private DashboardDay? _snapshot;

    /// <summary>"Updated 08:42, refreshing…" while the tiles show the last visit's numbers.</summary>
    public string? SnapshotNote => Overview is null && _snapshot is { } s
        ? $"Updated {s.Taken.ToString("g", CultureInfo.CurrentCulture)}, refreshing…"
        : null;

    private void ReadKeptState()
    {
        if (CurrentUser.UserId is not { } id) return;
        _state = DashboardStateStore.Default.Load(id);
        _snapshot = _state.Snapshot;
        HiddenCards = _state.HiddenCards.ToList();
        ShowTiles();
        OnPropertyChanged(nameof(ShowsSkeleton));
        OnPropertyChanged(nameof(SnapshotNote));
        OnPropertyChanged(nameof(HasCompliance));
        OnPropertyChanged(nameof(ComplianceText));
        OnPropertyChanged(nameof(ComplianceDetail));
        OnPropertyChanged(nameof(ComplianceParts));
    }

    /// <summary>Keeps this read's All sites tile counts as the next visit's snapshot and today's history entry.</summary>
    private void KeepSnapshot(DashboardOverview o, DateTime today)
    {
        if (CurrentUser.UserId is not { } id) return;
        var day = new DashboardDay
        {
            Day = today, Taken = DateTime.Now, Scheduled = o.ScheduledUnits, UpToDate = o.UpToDate, Overdue = o.Overdue,
            DueSoon = o.DueSoon, FollowUps = o.OpenFollowUps, Calibration = _calibrationsKnown ? ExpiredCalibrationCount : null
        };
        _state.Snapshot = day;
        _state.History = DashboardTrend.Record(_state.History, day);
        DashboardStateStore.Default.Save(id, _state);
    }

    private void SaveLayout()
    {
        if (CurrentUser.UserId is { } id) DashboardStateStore.Default.Save(id, _state);
        HiddenCards = _state.HiddenCards.ToList();
    }

    /* ===== More charts: the carousel (one card at a time), or the grid while customising ===== */

    /// <summary>The "More charts" carousel: one chart card at a time, moving on by itself until the user picks one.</summary>
    public ChartCardCarousel Carousel { get; } = new();

    partial void OnChartCardsChanged(IReadOnlyList<ChartCard> value) => Carousel.Load(value);

    /// <summary>The carousel is on screen: the charts are shown, no detail is open and Customise is off.</summary>
    public bool ShowsCarousel => ShowsChartGrid && !IsCustomising;

    /// <summary>Customise shows every card in a grid, each with Move up, Move down and Hide.</summary>
    public bool ShowsCardGrid => ShowsChartGrid && IsCustomising;

    /* ===== Customise (DSH-24) ===== */

    /// <summary>Customise is on: each chart card shows Move up, Move down and Hide; hidden cards can be shown again.</summary>
    [ObservableProperty] private bool _isCustomising;

    /// <summary>Titles of the chart cards the account hid.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHiddenCards))]
    private IReadOnlyList<string> _hiddenCards = [];

    public bool HasHiddenCards => HiddenCards.Count > 0;

    [RelayCommand]
    private void Customise() => IsCustomising = !IsCustomising;

    /// <summary>The overflow item's words: Customise, or Done Customising while it is on.</summary>
    public string CustomiseText => IsCustomising ? "Done Customising" : "Customise Cards…";

    partial void OnIsCustomisingChanged(bool value)
    {
        OnPropertyChanged(nameof(CustomiseText));
        if (value)
        {
            DetailCard = null;   // Customise works on the grid
            IsInsightsSection = true;
        }
        OnPropertyChanged(nameof(ShowsCarousel));
        OnPropertyChanged(nameof(ShowsCardGrid));
    }

    /// <summary>
    /// Esc on the page (DSH-19): closes the chart detail, else leaves Customise; false when there was nothing to close.
    /// </summary>
    public bool Back()
    {
        if (DetailCard is not null) DetailCard = null;
        else if (IsCustomising) IsCustomising = false;
        else return false;
        return true;
    }

    [RelayCommand]
    private void MoveCardUp(ChartCard? card) => MoveCard(card, -1);

    [RelayCommand]
    private void MoveCardDown(ChartCard? card) => MoveCard(card, 1);

    private void MoveCard(ChartCard? card, int by)
    {
        if (card is null) return;
        var titles = ChartCards.Select(c => c.Title).ToList();
        var at = titles.IndexOf(card.Title);
        var to = at + by;
        if (at < 0 || to < 0 || to >= titles.Count) return;
        (titles[at], titles[to]) = (titles[to], titles[at]);
        _state.CardOrder = titles;
        SaveLayout();
        ChartCards = Arrange(ChartCards, titles, _state.HiddenCards);
    }

    [RelayCommand]
    private void HideCard(ChartCard? card)
    {
        if (card is null || _state.HiddenCards.Contains(card.Title)) return;
        _state.HiddenCards.Add(card.Title);
        SaveLayout();
        ChartCards = ChartCards.Where(c => c.Title != card.Title).ToList();
    }

    /// <summary>Shows a hidden card again; it is computed now (hidden cards never were).</summary>
    [RelayCommand]
    private void ShowCard(string? title)
    {
        if (title is null || !_state.HiddenCards.Remove(title)) return;
        SaveLayout();
        LoadCharts();
    }

    /// <summary>Every card shown, in the default order.</summary>
    [RelayCommand]
    private void ResetLayout()
    {
        _state.HiddenCards.Clear();
        _state.CardOrder.Clear();
        SaveLayout();
        LoadCharts();
    }

    /// <summary>
    /// The cards without the hidden ones, in <paramref name="order"/> (titles); cards it doesn't name follow in their own order.
    /// </summary>
    public static IReadOnlyList<ChartCard> Arrange(IReadOnlyList<ChartCard> cards, IReadOnlyList<string> order, ICollection<string> hidden) =>
        cards.Where(c => !hidden.Contains(c.Title))
            .Select((c, i) => (Card: c, Default: i, At: IndexOf(order, c.Title)))
            .OrderBy(x => x.At).ThenBy(x => x.Default).Select(x => x.Card).ToList();

    private static int IndexOf(IReadOnlyList<string> order, string title)
    {
        for (var i = 0; i < order.Count; i++)
            if (order[i] == title) return i;
        return int.MaxValue;
    }

    /* ===== Chart detail (DSH-10, DSH-11) ===== */

    public const string LastThreeMonths = "3 months";
    public const string LastSixMonths = "6 months";
    public const string LastTwelveMonths = "12 months";
    public const string YearToDate = "Year to date";

    /// <summary>The detail's time ranges (per-month charts only).</summary>
    public IReadOnlyList<string> Ranges { get; } = [LastThreeMonths, LastSixMonths, LastTwelveMonths, YearToDate];

    /// <summary>The chart open full width in place of the grid; null shows the grid (Esc).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailOpen), nameof(ShowsChartGrid), nameof(DetailHasRanges), nameof(ShownDetailChart),
        nameof(ShowsCarousel), nameof(ShowsCardGrid))]
    private ChartCard? _detailCard;

    partial void OnDetailCardChanged(ChartCard? value) => ShowDetail();

    public bool IsDetailOpen => DetailCard is not null;

    public bool ShowsChartGrid => DetailCard is null && !IsFirstRun;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsThreeMonths), nameof(IsSixMonths), nameof(IsTwelveMonths), nameof(IsYearToDate))]
    private string _detailRange = LastTwelveMonths;

    // The detail's range as a segmented choice (one RadioButton per range).
    public bool IsThreeMonths { get => DetailRange == LastThreeMonths; set { if (value) DetailRange = LastThreeMonths; } }
    public bool IsSixMonths { get => DetailRange == LastSixMonths; set { if (value) DetailRange = LastSixMonths; } }
    public bool IsTwelveMonths { get => DetailRange == LastTwelveMonths; set { if (value) DetailRange = LastTwelveMonths; } }
    public bool IsYearToDate { get => DetailRange == YearToDate; set { if (value) DetailRange = YearToDate; } }

    partial void OnDetailRangeChanged(string value) => ShowDetail();

    /// <summary>The detail shows its table (Chart / Table switch, S6 view mode).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DetailAsChart))]
    private bool _detailAsTable;

    public bool DetailAsChart
    {
        get => !DetailAsTable;
        set => DetailAsTable = !value;
    }

    /// <summary>"31 in the last 3 months, 4 more than the 3 months before (27)".</summary>
    [ObservableProperty] private string _detailComparison = string.Empty;

    /// <summary>The detail's marks in the chosen range: its table, with the same drill links as the card.</summary>
    [ObservableProperty] private IReadOnlyList<ChartMark> _detailMarks = [];

    /// <summary>The detail's full chart (LiveCharts only here, DSH-27; the cards draw light bars).</summary>
    public ChartCarousel DetailChart { get; } = new();

    /// <summary>The detail's chart while the detail is open, else null: the view builds its LiveCharts controls only then (DSH-27).</summary>
    public ChartCarousel? ShownDetailChart => DetailCard is null ? null : DetailChart;

    public bool DetailHasRanges => DetailCard is { } c && IsMonthly(c.Title);

    /// <summary>Charts of counts per past month, which a time range and a comparison apply to.</summary>
    public static bool IsMonthly(string title) => title is DashboardCharts.TestsPerMonth or DashboardCharts.FailedResultsPerMonth
        or DashboardCharts.FollowUpsPerMonth or DashboardCharts.DoseReportsPerMonth;

    /// <summary>A card's title (Enter or Space): the chart full width.</summary>
    [RelayCommand]
    private void OpenDetail(ChartCard? card)
    {
        if (card is null) return;
        DetailRange = LastTwelveMonths;
        DetailAsTable = false;
        DetailCard = card;
    }

    /// <summary>Back to the grid (Esc).</summary>
    [RelayCommand]
    private void CloseDetail() => DetailCard = null;

    private void ShowDetail()
    {
        if (DetailCard is not { } card || LoadedCharts.FirstOrDefault(c => c.Title == card.Title) is not { } chart)
        {
            DetailMarks = [];
            DetailComparison = string.Empty;
            return;
        }
        var monthly = IsMonthly(chart.Title);
        var months = MonthsOf(DetailRange, DateTime.Today);
        var shown = monthly ? InRange(chart, months, ShowLastYear) : chart;
        DetailChart.Load([shown]);
        // A range of months lists each of its months in the table, a month with none too.
        DetailMarks = Card(shown, everyValue: monthly).Marks;
        DetailComparison = monthly ? Compare(chart, months) : string.Empty;
        OnPropertyChanged(nameof(LastYearText));
    }

    /// <summary>The months a range covers (Year to date: this year's months so far).</summary>
    public static int MonthsOf(string range, DateTime today) => range switch
    {
        LastThreeMonths => 3,
        LastSixMonths => 6,
        YearToDate => today.Month,
        _ => DashboardCharts.Months
    };

    /// <summary>
    /// A per-month chart's last <paramref name="months"/> months; with <paramref name="lastYear"/> it keeps the same months a year
    /// earlier for the ghost line (DSH.20), else drops them.
    /// </summary>
    public static DashboardChart InRange(DashboardChart chart, int months, bool lastYear = false) =>
        chart with
        {
            Values = chart.Values.TakeLast(months).ToList(),
            LastYear = lastYear && chart.HasLastYear ? chart.LastYear!.TakeLast(months).ToList() : null
        };

    /* ===== Same months last year (DSH.20) ===== */

    /// <summary>The detail of a per-month chart draws the same months a year earlier as a ghost line (kept per account).</summary>
    public bool ShowLastYear
    {
        get => _state.ShowLastYear;
        set
        {
            if (_state.ShowLastYear == value) return;
            _state.ShowLastYear = value;
            SaveLayout();
            OnPropertyChanged();
            OnPropertyChanged(nameof(LastYearText));
            ShowDetail();
        }
    }

    /// <summary>"Last year: 212 in the same 12 months" under the comparison while the ghost line shows; empty otherwise.</summary>
    public string LastYearText
    {
        get
        {
            if (!ShowLastYear || DetailCard is not { } card || LoadedCharts.FirstOrDefault(c => c.Title == card.Title) is not { HasLastYear: true } chart)
                return string.Empty;
            var months = MonthsOf(DetailRange, DateTime.Today);
            var then = chart.LastYear!.TakeLast(months).Sum();
            var now = chart.Values.TakeLast(months).Sum(v => v.Count);
            var period = months == 1 ? "month" : $"{months} months";
            return $"Same {period} last year: {then} ({(now - then) switch { 0 => "no change", > 0 and var d => $"{d} more now", var d => $"{-d} fewer now" }})";
        }
    }

    /// <summary>The range's total against the same number of months before it, when the chart holds them.</summary>
    public static string Compare(DashboardChart chart, int months)
    {
        if (chart.IsMeasure || chart.Lines is not null || months * 2 > chart.Values.Count)
            return "Not enough months shown to compare with the period before";
        var now = chart.Values.TakeLast(months).Sum(v => v.Count);
        var before = chart.Values.SkipLast(months).TakeLast(months).Sum(v => v.Count);
        var period = months == 1 ? "month" : $"{months} months";
        var change = now - before;
        return change switch
        {
            0 => $"{now} in the last {period}, the same as the {period} before",
            > 0 => $"{now} in the last {period}, {change} more than the {period} before ({before})",
            _ => $"{now} in the last {period}, {-change} fewer than the {period} before ({before})"
        };
    }
}
