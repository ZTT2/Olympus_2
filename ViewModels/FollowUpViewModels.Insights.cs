using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// Insights as a one-line strip (FUP-10): pills that count what needs action and are filters themselves ("3 critical",
// "2 not told", "4 open over 30 days", "Cedar Ridge 5"). The age and site charts are the Dashboard's (Dashboard = visuals).
public partial class FollowUpsViewModel
{
    // Insights shown or hidden, remembered for the session.
    private static bool s_showInsights = true;

    /// <summary>The insights strip is shown (the header's Insights button).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsInsights), nameof(InsightsToggleLabel))]
    private bool _showInsights;

    public string InsightsToggleLabel => ShowInsights ? "Hide Insights" : "Insights";

    partial void OnShowInsightsChanged(bool value) => s_showInsights = value;

    [RelayCommand]
    private void ToggleInsights() => ShowInsights = !ShowInsights;

    /// <summary>The pills of the strip (only those with something to count).</summary>
    public BulkObservableCollection<FollowUpInsight> Insights { get; } = new();

    public bool HasOpenFollowUps => _all.Any(r => r.Issue.IsOpen);

    /// <summary>The strip shows: Insights on, and something open to count.</summary>
    public bool ShowsInsights => ShowInsights && Insights.Count > 0;

    private void RebuildInsights()
    {
        var query = Filters.Query;
        var open = _all.Where(r => r.Issue.IsOpen && GroupChip.Keep(query, r.SiteId)).ToList();
        var pills = new List<FollowUpInsight>();
        var critical = open.Count(r => r.IsCritical);
        if (critical > 0)
            pills.Add(new(FollowUpInsight.CriticalKey, $"{critical} critical", StatusBadgeCell.Bad, Filters.ValueOf(SeverityChip) == TestIssues.Critical));
        var notTold = open.Count(r => r.IsSiteNotTold);
        if (notTold > 0) pills.Add(new(FollowUpInsight.NotToldKey, $"{notTold} not told", StatusBadgeCell.Warn, Filters.IsOn(NotToldChip)));
        var old = open.Count(r => r.IsOld);
        if (old > 0) pills.Add(new(FollowUpInsight.OldKey, $"{old} open over 30 days", StatusBadgeCell.Warn, Filters.IsOn(OldChip)));
        var top = open.GroupBy(r => r.SiteKey).OrderByDescending(g => g.Count()).ThenBy(g => g.First().SiteText, StringComparer.CurrentCultureIgnoreCase)
            .FirstOrDefault();
        if (top is not null && top.Count() > 1)
            pills.Add(new(FollowUpInsight.SitePrefix + top.Key.ToString(CultureInfo.InvariantCulture), $"{top.First().SiteText} {top.Count()}",
                StatusBadgeCell.Neutral, SelectedSite?.SiteId == top.Key));
        Insights.ReplaceAll(pills);
        OnPropertyChanged(nameof(HasOpenFollowUps));
        OnPropertyChanged(nameof(ShowsInsights));
    }

    /// <summary>
    /// A pill: turns its filter on (critical: Severity Critical; not told; open over 30 days; the busiest site: the scope chip),
    /// or off again when it is already on. The filter shows in the bar as a removable chip.
    /// </summary>
    [RelayCommand]
    private void ApplyInsight(string? key)
    {
        if (key is null) return;
        if (Filters.Chip(ResolvedChip) is { IsActive: true } resolved) resolved.IsActive = false;   // the insights count open ones
        switch (key)
        {
            case FollowUpInsight.CriticalKey:
                Filters.Chip(SeverityChip)?.Choose(Filters.ValueOf(SeverityChip) == TestIssues.Critical ? null : TestIssues.Critical);
                break;
            case FollowUpInsight.NotToldKey:
                if (Filters.Chip(NotToldChip) is { } notTold) notTold.IsActive = !notTold.IsActive;
                break;
            case FollowUpInsight.OldKey:
                if (Filters.Chip(OldChip) is { } old) old.IsActive = !old.IsActive;
                break;
            default:
                if (key.StartsWith(FollowUpInsight.SitePrefix, StringComparison.Ordinal)
                    && int.TryParse(key.AsSpan(FollowUpInsight.SitePrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var siteId))
                    SelectedSite = SelectedSite?.SiteId == siteId ? FollowUpSiteOption.All
                        : SiteOptions.FirstOrDefault(s => s.SiteId == siteId) ?? FollowUpSiteOption.All;
                break;
        }
    }
}

/// <summary>A pill of the Follow-ups insights strip: its count as words, its tone, and whether its filter is on.</summary>
public sealed record FollowUpInsight(string Key, string Text, string Tone, bool IsActive)
{
    public const string CriticalKey = "critical", NotToldKey = "nottold", OldKey = "old", SitePrefix = "site:";

    public string Tip => IsActive ? $"{Text}: shown. Select again to show every follow-up." : $"{Text}: select to show only these.";
}
