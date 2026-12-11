using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Analytics;

/// <summary>One bar of an analytics card: a label, its value (the bar's length against the card's longest), the text shown and a tone.</summary>
/// <param name="Tone">"Ok", "Warn", "Bad" or a theme brush key such as "ChartSeries1".</param>
public sealed record AnalyticsBar(string Label, double Value, string ValueText, string Tone = "ChartSeries1", string? Tip = null);

/// <summary>
/// What an analytics panel shows (shared block #18): a headline number with its caption, and a list of bars. Either may be empty;
/// with neither, <see cref="EmptyText"/> says why.
/// </summary>
public sealed record AnalyticsCard(string Title, string Description, IReadOnlyList<AnalyticsBar> Bars,
    string? Headline = null, string? HeadlineCaption = null, string EmptyText = "No data yet.")
{
    public bool HasHeadline => !string.IsNullOrEmpty(Headline);

    public bool HasBars => Bars.Count > 0;

    public bool IsEmpty => !HasHeadline && !HasBars;
}

/// <summary>
/// A pluggable panel of an analytics workspace (shared block #18; first the Equipment Manager's fleet insights, EQM.18; later
/// Follow-ups failure frequency, the QC heat map, Test Suites statistics and others). A page makes its panels over its own data;
/// the workspace (<c>AnalyticsWorkspaceViewModel</c>, <c>Views/Shared/AnalyticsWorkspaceView</c>) shows them as cards, lets the user
/// pick which are shown and builds them again when the page's data changes. <see cref="Build"/> must not read the database:
/// the page reads first and hands the panel plain data.
/// </summary>
public interface IAnalyticsPanel
{
    /// <summary>A stable key (kept with the page's saved view to remember which panels are shown).</summary>
    string Key { get; }

    /// <summary>The panel's name on its chip and card.</summary>
    string Title { get; }

    /// <summary>Builds the card from the data the page holds now.</summary>
    AnalyticsCard Build();
}

/// <summary>A panel made from a delegate: the simplest way for a page to add one.</summary>
public sealed class AnalyticsPanel(string key, string title, Func<AnalyticsCard> build) : IAnalyticsPanel
{
    public string Key { get; } = key;

    public string Title { get; } = title;

    public AnalyticsCard Build() => build();
}
