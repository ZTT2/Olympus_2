using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// The insights strip above the Inbox and the Timeline: open follow-ups by age (stacked by severity) and by site. A
// segment or a site filters both views; the filter shows as a chip that removes it.
public partial class FollowUpsViewModel
{
    /// <summary>The tallest age bar, in device-independent pixels (the band with the most open follow-ups).</summary>
    public const double AgeBarMaxHeight = 120;

    /// <summary>The shortest segment: tall enough to read its count and to click.</summary>
    public const double AgeSegmentMinHeight = 24;

    /// <summary>The age chart's height: the tallest bar plus room for two raised short segments above it.</summary>
    public const double AgeChartHeight = AgeBarMaxHeight + 2 * AgeSegmentMinHeight;

    /// <summary>Show Insights / Hide Insights: remembered while the app runs.</summary>
    private static bool s_showInsights = true;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(InsightsToggleLabel))]
    private bool _showInsights;

    partial void OnShowInsightsChanged(bool value) => s_showInsights = value;

    public string InsightsToggleLabel => ShowInsights ? "Hide Insights" : "Show Insights";

    [RelayCommand]
    private void ToggleInsights() => ShowInsights = !ShowInsights;

    /// <summary>The age bands of open follow-ups, each with a segment per severity (most severe on top).</summary>
    public BulkObservableCollection<FollowUpAgeBand> AgeBands { get; } = new();

    /// <summary>Open follow-ups per site, most first.</summary>
    public BulkObservableCollection<FollowUpSiteBar> SiteBars { get; } = new();

    public bool HasOpenFollowUps => _all.Any(r => r.Issue.IsOpen);

    // "age:{band}:{severity}" or "site:{site name}"; null = no insights filter.
    private string? _insightKey;

    /// <summary>The insights filter in force, or null.</summary>
    public FollowUpInsightFilter? InsightFilter => FollowUpInsightFilter.From(_insightKey);

    public bool HasInsightFilter => _insightKey is not null;
    public string InsightFilterLabel => InsightFilter?.Label ?? string.Empty;

    /// <summary>A segment or a site bar: filters both views to it; the same one again removes the filter.</summary>
    [RelayCommand]
    private void ToggleInsightFilter(string? key)
    {
        _insightKey = key is null || key == _insightKey ? null : key;
        // The insights count open follow-ups: filtering the Resolved folder by them would show nothing, so go to Open.
        if (_insightKey is not null && Folder.Key == FollowUpFolder.Resolved)
        {
            SelectFolder(Folders[0]);
            return;
        }

        ApplyFilter();
    }

    [RelayCommand]
    private void RemoveInsightFilter()
    {
        if (_insightKey is null) return;
        _insightKey = null;
        ApplyFilter();
    }

    private void RebuildInsights()
    {
        var open = _all.Where(r => r.Issue.IsOpen).ToList();
        var bands = FollowUpInsightFilter.AgeBands.Select((label, i) => (label, rows: open.Where(r => FollowUpInsightFilter.BandOf(r.DaysOpen) == i).ToList())).ToList();
        var tallest = Math.Max(1, bands.Max(b => b.rows.Count));
        AgeBands.ReplaceAll(bands.Select((b, i) => new FollowUpAgeBand(b.label,
            new[] { TestIssues.Critical, TestIssues.Major, TestIssues.Minor }.Select(sev =>
            {
                var n = b.rows.Count(r => r.Issue.Severity == sev || (sev == TestIssues.Minor && r.IsMinor));
                var key = FollowUpInsightFilter.AgeKey(i, sev);
                return new FollowUpAgeSegment(key, sev, n, Math.Max(AgeSegmentMinHeight, n * AgeBarMaxHeight / tallest), _insightKey == key, _insightKey is not null && _insightKey != key,
                    $"{n} {sev} {(n == 1 ? "follow-up" : "follow-ups")} open {b.label}");
            }).Where(s => s.Count > 0).ToList(), b.rows.Count)));

        var sites = open.GroupBy(r => r.SiteKey).OrderByDescending(g => g.Count()).ThenBy(g => g.First().SiteText, StringComparer.CurrentCultureIgnoreCase).ToList();
        var most = sites.Count == 0 ? 1 : sites.Max(g => g.Count());
        SiteBars.ReplaceAll(sites.Select(g =>
        {
            var name = g.First().SiteText;
            var key = FollowUpInsightFilter.SiteKey(g.Key, name);
            return new FollowUpSiteBar(key, name, g.Count(), most, _insightKey == key);
        }));

        OnPropertyChanged(nameof(HasOpenFollowUps));
        OnPropertyChanged(nameof(HasInsightFilter));
        OnPropertyChanged(nameof(InsightFilterLabel));
        OnPropertyChanged(nameof(InsightFilter));
    }
}

/// <summary>The insights filter: an age band of one severity, or a site. Both views show only open follow-ups that match.</summary>
public sealed record FollowUpInsightFilter(string Key, string Label, Func<IssueRow, bool> Test)
{
    public static readonly IReadOnlyList<string> AgeBands = new[] { "0–7 days", "8–14 days", "15–30 days", "Over 30 days" };

    /// <summary>The age band (index into <see cref="AgeBands"/>) of a follow-up open for <paramref name="days"/> days.</summary>
    public static int BandOf(int days) => days <= 7 ? 0 : days <= 14 ? 1 : days <= 30 ? 2 : 3;

    public static string AgeKey(int band, string severity) => $"age:{band}:{severity}";
    /// <summary>"site:{id}:{name}": the id picks the site (two sites may share a name), the name is the chip's label.</summary>
    public static string SiteKey(int siteId, string name) => $"site:{siteId.ToString(System.Globalization.CultureInfo.InvariantCulture)}:{name}";

    public static FollowUpInsightFilter? From(string? key)
    {
        if (key is null) return null;
        if (key.StartsWith("site:", StringComparison.Ordinal))
        {
            var rest = key[5..];
            var colon = rest.IndexOf(':');
            if (colon < 0 || !int.TryParse(rest[..colon], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var siteId)) return null;
            return new(key, rest[(colon + 1)..], r => r.Issue.IsOpen && r.SiteKey == siteId);
        }

        var parts = key.Split(':');
        if (parts.Length != 3 || !int.TryParse(parts[1], out var band) || band < 0 || band >= AgeBands.Count) return null;
        var severity = parts[2];
        return new(key, $"{severity} · {AgeBands[band]}", r => r.Issue.IsOpen && BandOf(r.DaysOpen) == band
            && (r.Issue.Severity == severity || (severity == TestIssues.Minor && r.IsMinor)));
    }
}

/// <summary>One age band of the insights strip: its label, total and severity segments.</summary>
public sealed record FollowUpAgeBand(string Label, IReadOnlyList<FollowUpAgeSegment> Segments, int Total)
{
    public bool IsEmpty => Total == 0;
}

/// <summary>One severity's part of an age bar: a button that filters to it.</summary>
public sealed record FollowUpAgeSegment(string Key, string Severity, int Count, double Height, bool IsActive, bool IsDimmed, string Tip)
{
    public bool IsCritical => Severity == TestIssues.Critical;
    public bool IsMajor => Severity == TestIssues.Major;
    public bool IsMinor => !IsCritical && !IsMajor;
}

/// <summary>One site's bar in the insights strip: open follow-ups at that site, out of the most at any site.</summary>
public sealed record FollowUpSiteBar(string Key, string Site, int Count, int Most, bool IsActive)
{
    public string Tip => $"{Site}: {Count} open. Select to show only this site.";
}
