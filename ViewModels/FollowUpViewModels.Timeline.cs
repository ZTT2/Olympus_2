using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

// The Timeline view: one lane per unit, a bar per follow-up from the day it opened to the day it was resolved (or today),
// a mark on the day the site was told. A bar opens its follow-up in the detail pane; the insights filter dims the rest.
public partial class FollowUpsViewModel
{
    /// <summary>A bar this narrow (share of the range) or narrower shows its test name beside it, not inside.</summary>
    private const double InsideLabelMinWidth = 0.14;

    /// <summary>Last 6 Weeks instead of the whole history (oldest follow-up shown to a week after today).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsWholeRange))]
    private bool _isRecentRange;

    public bool IsWholeRange
    {
        get => !IsRecentRange;
        set => IsRecentRange = !value;
    }

    partial void OnIsRecentRangeChanged(bool value) => RebuildTimeline();

    /// <summary>Show Resolved (timeline): draws resolved follow-ups as dashed bars.</summary>
    [ObservableProperty] private bool _showResolved = true;
    partial void OnShowResolvedChanged(bool value)
    {
        if (NeedsResolved && !_loadedResolved) Reload(keepEdits: true);
        else RebuildTimeline();
    }

    public BulkObservableCollection<FollowUpTimelineLane> Lanes { get; } = new();

    /// <summary>The axis: a label at each month (whole range) or each Monday (last 6 weeks).</summary>
    public BulkObservableCollection<FollowUpTimelineItem> Ticks { get; } = new();

    public bool LanesEmpty => Lanes.Count == 0;

    /// <summary>The timeline is read and has no lane (not while the skeleton shows).</summary>
    public bool ShowsLanesEmpty => IsLoaded && Lanes.Count == 0;
    public string WholeRangeLabel { get; private set; } = "All";

    public string TimelineCount
    {
        get
        {
            var open = _all.Count(r => r.Issue.IsOpen);
            return $"{open} open · {_all.Count - open} resolved";
        }
    }

    public string TimelineHint => Filters.HasActiveFilters || SelectedSite?.SiteId is not null ? "Bars outside the filters are dimmed."
        : HasSelected ? "Select another bar to switch, or close the details."
        : "Select a bar to open its follow-up beside the timeline.";

    private void RebuildTimeline()
    {
        // Built only while it is shown (switching to it builds it).
        if (!IsTimeline) return;
        var today = DateTime.Today;
        var shown = _all.Where(r => ShowResolved || r.Issue.IsOpen).ToList();
        // An unreadable opened date (MinValue) or one before the last ten years would stretch the axis to nothing.
        var dated = _all.Select(r => r.Issue.OpenedDate).Where(d => d > today.AddYears(-10)).ToList();
        var oldest = dated.Count == 0 ? today.AddDays(-30) : dated.Min().ToLocalTime().Date;
        var wholeStart = new DateTime(oldest.Year, oldest.Month, 1);
        var start = IsRecentRange ? today.AddDays(-42) : wholeStart;
        var end = today.AddDays(7);
        var span = Math.Max(1, (end - start).TotalDays);
        double At(DateTime day) => Math.Clamp((day.Date - start).TotalDays / span, 0, 1);

        WholeRangeLabel = $"{wholeStart:MMM yyyy} – {today:MMM yyyy}";
        OnPropertyChanged(nameof(WholeRangeLabel));

        var tickDays = new List<(DateTime Day, string Label)>();
        if (IsRecentRange)
        {
            var monday = start.AddDays(((int)DayOfWeek.Monday - (int)start.DayOfWeek + 7) % 7);
            for (var d = monday; d <= end; d = d.AddDays(7)) tickDays.Add((d, d.ToString("MMM d", CultureInfo.CurrentCulture)));
        }
        else
        {
            // Every month over a short history; every quarter (from January, April, July, October) over a long one.
            var step = (end - wholeStart).TotalDays > 270 ? 3 : 1;
            var first = step == 1 ? wholeStart : new DateTime(wholeStart.Year, (wholeStart.Month - 1) / 3 * 3 + 1, 1);
            for (var d = first; d <= end; d = d.AddMonths(step))
                if (d >= wholeStart) tickDays.Add((d, d.ToString(d.Month == 1 || tickDays.Count == 0 ? "MMM yyyy" : "MMM", CultureInfo.CurrentCulture)));
        }

        Ticks.ReplaceAll(tickDays.Select(t => FollowUpTimelineItem.Tick(At(t.Day), t.Label))
            .Append(FollowUpTimelineItem.TodayTag(At(today))));

        var query = Filters.Query;
        var lanes = new List<FollowUpTimelineLane>();
        foreach (var unit in shown.GroupBy(r => r.Issue.UnitId)
                     .OrderBy(g => g.First().SiteText, StringComparer.CurrentCultureIgnoreCase)
                     .ThenBy(g => g.First().UnitText, StringComparer.CurrentCultureIgnoreCase))
        {
            var items = new List<FollowUpTimelineItem>();
            items.AddRange(tickDays.Select(t => FollowUpTimelineItem.GridLine(At(t.Day))));
            foreach (var row in unit.OrderBy(r => r.Issue.OpenedDate))
            {
                var opened = row.Issue.OpenedDate.ToLocalTime().Date;
                var closed = row.Issue.ResolvedDate?.ToLocalTime().Date ?? today;
                if (closed < start || opened > end) continue;
                var (a, b) = (At(opened), At(closed));
                var bar = FollowUpTimelineItem.Bar(row, a, Math.Max(b, a + 0.006), b - a >= InsideLabelMinWidth,
                    dimmed: !MatchesFilters(row, query), selected: ReferenceEquals(row, Selected));
                items.Add(bar);
                if (!bar.LabelInside) items.Add(FollowUpTimelineItem.OutsideLabel(bar));
                if (row.Issue.NotifiedDate is { } told && told.Date >= start && told.Date <= end)
                    items.Add(FollowUpTimelineItem.ToldMark(At(told), "Site told " + told.ToIsoDay(), bar.IsDimmed));
            }

            items.Add(FollowUpTimelineItem.TodayLine(At(today)));
            var first = unit.First();
            if (items.Any(i => i.IsBar)) lanes.Add(new FollowUpTimelineLane(first.Unit is null ? "(deleted unit)" : Olympus_2.Services.ExportService.UnitLabel(first.Unit),
                $"{first.Unit?.Modality} · {first.SiteText}", items));
        }

        Lanes.ReplaceAll(lanes);
        OnPropertyChanged(nameof(LanesEmpty));
        OnPropertyChanged(nameof(ShowsLanesEmpty));
        OnPropertyChanged(nameof(TimelineCount));
        OnPropertyChanged(nameof(TimelineHint));
    }

    /// <summary>The selection changed: only the bars' selected look changes, so the lanes are not rebuilt.</summary>
    private void RefreshTimelineSelection()
    {
        foreach (var item in Lanes.SelectMany(l => l.Items).Where(i => i.IsBar))
            item.IsSelected = ReferenceEquals(item.Row, Selected);
        OnPropertyChanged(nameof(TimelineHint));
    }
}

/// <summary>A unit's lane on the timeline: its name, a second line (modality · site), and what is drawn in it.</summary>
public sealed record FollowUpTimelineLane(string Title, string Sub, IReadOnlyList<FollowUpTimelineItem> Items);

/// <summary>
/// One thing drawn in a lane or on the axis, placed by share of the time range (<see cref="Start"/> to <see cref="End"/>,
/// 0 to 1): a follow-up's bar, its label beside a narrow bar, the site-told mark, a grid line, today's line or tag, a tick.
/// </summary>
public sealed partial class FollowUpTimelineItem : ObservableObject
{
    private FollowUpTimelineItem(double start, double end, bool centred)
    {
        Start = start;
        End = end;
        Centred = centred;
    }

    public double Start { get; }
    public double End { get; }

    /// <summary>Centred on <see cref="Start"/> (marks, lines) rather than starting there.</summary>
    public bool Centred { get; }

    public IssueRow? Row { get; private init; }
    public string Label { get; private init; } = string.Empty;
    public string Tip { get; private init; } = string.Empty;
    public bool IsBar { get; private init; }
    public bool IsOutsideLabel { get; private init; }
    public bool IsToldMark { get; private init; }
    public bool IsGridLine { get; private init; }
    public bool IsTodayLine { get; private init; }
    public bool IsTodayTag { get; private init; }
    public bool IsTick { get; private init; }
    public bool LabelInside { get; private init; }
    public bool IsDimmed { get; private init; }

    [ObservableProperty] private bool _isSelected;

    public bool IsResolved => Row is { Issue.IsOpen: false };
    public bool IsCritical => Row is { IsCritical: true } && !IsResolved;
    public bool IsMajor => Row is { IsMajor: true } && !IsResolved;
    public bool IsMinor => Row is { IsMinor: true } && !IsResolved;

    public static FollowUpTimelineItem Bar(IssueRow row, double start, double end, bool labelInside, bool dimmed, bool selected) =>
        new(start, end, false)
        {
            Row = row, IsBar = true, LabelInside = labelInside, IsDimmed = dimmed, IsSelected = selected,
            Label = labelInside ? row.Issue.TestName : string.Empty,
            Tip = $"{row.Issue.TestName}, {row.Issue.Severity}, opened {row.Opened}"
                  + (row.Issue.IsOpen ? $", open {row.DaysOpen} days" : $", resolved {row.ResolvedText}"),
        };

    /// <summary>A narrow bar's name: after the bar, or before it when the bar ends in the last quarter (near today).</summary>
    public static FollowUpTimelineItem OutsideLabel(FollowUpTimelineItem bar) => bar.End > 0.75
        ? new(bar.Start, bar.Start, false) { Row = bar.Row, IsOutsideLabel = true, Before = true, Label = bar.Row!.Issue.TestName, IsDimmed = bar.IsDimmed }
        : new(bar.End, bar.End, false) { Row = bar.Row, IsOutsideLabel = true, Label = bar.Row!.Issue.TestName, IsDimmed = bar.IsDimmed };

    /// <summary>Ends at <see cref="Start"/> rather than starting there.</summary>
    public bool Before { get; private init; }

    public static FollowUpTimelineItem ToldMark(double at, string tip, bool dimmed) => new(at, at, true) { IsToldMark = true, Tip = tip, IsDimmed = dimmed };
    public static FollowUpTimelineItem GridLine(double at) => new(at, at, true) { IsGridLine = true };
    public static FollowUpTimelineItem TodayLine(double at) => new(at, at, true) { IsTodayLine = true };
    public static FollowUpTimelineItem TodayTag(double at) => new(at, at, true) { IsTodayTag = true, Label = "Today" };
    public static FollowUpTimelineItem Tick(double at, string label) => new(at, at, false) { IsTick = true, Label = label };
}
