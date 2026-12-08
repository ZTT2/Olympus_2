namespace Olympus_2.Models.Testing;

/// <summary>
/// Why an open follow-up is escalated: its site has not been told after <see cref="SiteNotToldDays"/> days, or it is
/// Critical and still open after <see cref="CriticalOpenDays"/> days. Derived, never stored. The two limits are fixed
/// for the practice (there is no Admin setting for follow-ups).
/// </summary>
/// <param name="SiteNotTold">Open more than <see cref="SiteNotToldDays"/> days and the site has not been told.</param>
/// <param name="CriticalOpenTooLong">Critical and open more than <see cref="CriticalOpenDays"/> days.</param>
/// <param name="DaysOpen">Days since the follow-up was opened.</param>
public sealed record FollowUpEscalation(bool SiteNotTold, bool CriticalOpenTooLong, int DaysOpen)
{
    /// <summary>An open follow-up whose site is not told after more than this many days is escalated.</summary>
    public const int SiteNotToldDays = 7;

    /// <summary>An open Critical follow-up is escalated after more than this many days.</summary>
    public const int CriticalOpenDays = 30;

    /// <summary>
    /// The badge text: "Not told 9 days" (the site still has to be told, so that comes first), else "Open 41 days".
    /// </summary>
    public string Text => SiteNotTold ? $"Not told {DaysOpen.Plural("day")}" : $"Open {DaysOpen.Plural("day")}";

    /// <summary>The longer explanation, for a tooltip.</summary>
    public string Reason => (SiteNotTold, CriticalOpenTooLong) switch
    {
        (true, true) => $"Critical, open {DaysOpen.Plural("day")} and the site has not been told",
        (true, false) => $"The site has not been told after {DaysOpen.Plural("day")} (limit {SiteNotToldDays} days)",
        _ => $"Critical and open {DaysOpen.Plural("day")} (limit {CriticalOpenDays} days)"
    };

    /// <summary>
    /// The escalation of a follow-up open <paramref name="daysOpen"/> days, or null when it is not escalated (resolved,
    /// or within both limits).
    /// </summary>
    public static FollowUpEscalation? Of(TestIssue issue, int daysOpen) =>
        Of(issue.IsOpen, issue.Severity, issue.NotifiedDate is not null, daysOpen);

    /// <inheritdoc cref="Of(TestIssue, int)"/>
    public static FollowUpEscalation? Of(bool isOpen, string? severity, bool siteTold, int daysOpen)
    {
        if (!isOpen) return null;
        var notTold = !siteTold && daysOpen > SiteNotToldDays;
        var critical = severity == TestIssues.Critical && daysOpen > CriticalOpenDays;
        return notTold || critical ? new FollowUpEscalation(notTold, critical, daysOpen) : null;
    }
}
