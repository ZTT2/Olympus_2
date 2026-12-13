using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Dashboard;

/// <summary>One open follow-up whose next step is the site's (DSH.16): the follow-up, what it waits on and the days it has waited.</summary>
public sealed record SiteWaitingItem(TestIssue Issue, string Reason, int DaysWaiting);

/// <summary>The Waiting on sites tile (DSH.16): how many follow-ups wait on the site, split by days waiting.</summary>
public sealed record SiteWaitingSummary(IReadOnlyList<SiteWaitingItem> Items)
{
    public int Count => Items.Count;

    /// <summary>The count in each of <see cref="WaitingOnSites.Bands"/>, in order.</summary>
    public IReadOnlyList<int> ByBand => WaitingOnSites.Bands.Select((_, i) => Items.Count(x => WaitingOnSites.BandOf(x.DaysWaiting) == i)).ToList();

    /// <summary>The longest wait, in days (0 with none).</summary>
    public int Longest => Items.Count == 0 ? 0 : Items.Max(i => i.DaysWaiting);

    /// <summary>Warn once any has waited 30 days or more, Info otherwise.</summary>
    public string Tone => Longest >= WaitingOnSites.LongDays ? "Warn" : "Info";

    /// <summary>"3 under 7 d · 1 7–29 d · 1 30 d or more"; "Nothing waits on a site" with none.</summary>
    public string Hint => Count == 0 ? "Nothing waits on a site"
        : string.Join(" · ", ByBand.Select((n, i) => (n, i)).Where(x => x.n > 0).Select(x => $"{x.n} {WaitingOnSites.Bands[x.i]}"));
}

/// <summary>
/// Follow-ups where the ball is with the site (DSH.16): waiting on the client, a service engineer or parts (the follow-up's Waiting
/// on, FUP.03), or told to the site and answered Service booked but not yet Fixed. Separates what the physicist can do from what
/// they chase. Pure.
/// </summary>
public static class WaitingOnSites
{
    /// <summary>The waiting reasons that put the next step with the site.</summary>
    public static readonly IReadOnlyList<string> SiteReasons = new[] { WaitingReasons.Client, WaitingReasons.ServiceEngineer, WaitingReasons.Parts };

    /// <summary>The client answer that says service is booked (a fix not confirmed yet).</summary>
    public const string ServiceBooked = Olympus.Sync.Contracts.ClientWrites.ServiceBooked;

    public const int ShortDays = 7, LongDays = 30;

    /// <summary>The day bands of the tile, shortest first.</summary>
    public static readonly IReadOnlyList<string> Bands = new[] { "under 7 d", "7–29 d", "30 d or more" };

    public static int BandOf(int days) => days < ShortDays ? 0 : days < LongDays ? 1 : 2;

    /// <summary>The open follow-ups that wait on their site, longest wait first.</summary>
    public static SiteWaitingSummary Build(IEnumerable<TestIssue> issues, DateTime today) =>
        new(issues.Where(i => i.IsOpen).Select(i => Item(i, today)).OfType<SiteWaitingItem>()
            .OrderByDescending(i => i.DaysWaiting).ThenBy(i => i.Issue.Id).ToList());

    /// <summary>The follow-up as a waiting item, or null when its next step is not the site's.</summary>
    public static SiteWaitingItem? Item(TestIssue issue, DateTime today)
    {
        var since = issue.NotifiedDate ?? issue.OpenedDate.ToLocalTime();
        var days = Math.Max(0, (today.Date - since.Date).Days);
        if (issue.Track.WaitingOn is { } reason && SiteReasons.Contains(reason, StringComparer.Ordinal))
            return new SiteWaitingItem(issue, WaitingReasons.Label(reason, issue.Track.WaitingNote), days);
        if (!issue.Track.IsWaiting && issue.NotifiedDate is not null && issue.Response is { Kind: ServiceBooked } booked)
            return new SiteWaitingItem(issue, $"{booked.Text}, fix not confirmed", Math.Max(0, (today.Date - booked.Date.Date).Days));
        return null;
    }
}
