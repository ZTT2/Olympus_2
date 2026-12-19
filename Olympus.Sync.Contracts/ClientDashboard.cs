namespace Olympus.Sync.Contracts;

/// <summary>
/// <c>GET /client/dashboard</c> answer: the signed-in account's sites with their units' due states on <see cref="Today"/>
/// (the service's UTC date). Shared by the desktop app and the browser client.
/// </summary>
public sealed record ClientDashboardResponse(DateOnly Today, IReadOnlyList<ClientDashboardSite> Sites, IReadOnlyList<ClientOnCall>? OnCall = null, string? Language = null);

/// <summary>
/// One line of the on-call rota (B3.03): who to ring, on what number and when they answer, for the week that starts on <see cref="WeekStart"/> (a Monday). The service sends the
/// lines of its own UTC week and the weeks either side, so a client far from UTC still finds its own local week; <see cref="ForDay"/> picks them.
/// </summary>
public sealed record ClientOnCall(string Person, string? Phone, string? Hours, DateOnly WeekStart)
{
    /// <summary>"Dana Reyes, 555-0100, 24 hours".</summary>
    public string Text => string.Join(", ", new[] { Person, Phone, Hours }.Where(t => !string.IsNullOrWhiteSpace(t)));

    /// <summary>The Monday of the week that holds <paramref name="day"/>.</summary>
    public static DateOnly Monday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The lines of the week that holds <paramref name="day"/> (the client's own local date).</summary>
    public static IReadOnlyList<ClientOnCall> ForDay(IEnumerable<ClientOnCall>? lines, DateOnly day) =>
        lines?.Where(l => l.WeekStart == Monday(day)).ToList() ?? [];
}

/// <summary>
/// One site: how many units it has (retired units left out), how many are overdue (never tested counts as overdue), how
/// many are due within <see cref="DueRules.DueSoonDays"/> days, and its most urgent units, at most
/// <see cref="ClientDashboardSite.MaxUnits"/>.
/// </summary>
public sealed record ClientDashboardSite(string SiteUid, string SiteName, int UnitCount, int Overdue, int DueSoon,
    IReadOnlyList<ClientDashboardUnit> Units)
{
    /// <summary>The most units a site lists; the counts always cover every unit.</summary>
    public const int MaxUnits = 25;
}

/// <summary>One unit's due state. <see cref="State"/> is one of the <see cref="UnitDueState"/> names.</summary>
public sealed record ClientDashboardUnit(string UnitUid, string Label, string? Modality, string? Room, string State,
    DateOnly? LastTested, DateOnly? NextDue);

/// <summary>A unit's place against its test interval, as text on the wire.</summary>
public static class UnitDueState
{
    public const string NotScheduled = "NotScheduled";
    public const string NeverTested = "NeverTested";
    public const string Overdue = "Overdue";
    public const string DueSoon = "DueSoon";
    public const string UpToDate = "UpToDate";
    public const string Retired = "Retired";

    /// <summary>The practice set the unit Out of service: its due date waits (Q76).</summary>
    public const string Paused = "Paused";

    /// <summary>True for the states the dashboard counts as overdue.</summary>
    public static bool IsOverdue(string state) => state is Overdue or NeverTested;

    /// <summary>Most urgent first: never tested, overdue, due soon, up to date, not scheduled, retired.</summary>
    public static int Urgency(string state) => state switch
    {
        NeverTested => 0, Overdue => 1, DueSoon => 2, UpToDate => 3, NotScheduled => 4, _ => 5
    };
}

/// <summary>
/// Test interval and due-date rules without a database (the same rules as the desktop app's <c>TestSchedule</c>): a unit is
/// due its interval after its latest completed test; a unit never tested is due now. The interval is the unit's own, else
/// its site's rule for its modality, else the site's rule for every modality, else the modality's standard interval, else
/// <see cref="DefaultIntervalMonths"/>. Zero months means not scheduled.
/// </summary>
public static class DueRules
{
    public const int DefaultIntervalMonths = 12;

    /// <summary>"Due soon" means due within this many days.</summary>
    public const int DueSoonDays = 30;

    /// <summary>The interval in months that applies (null: not scheduled).</summary>
    public static int? IntervalFor(int? unitMonths, int? siteModalityRule, int? siteAnyModalityRule, int? standardMonths)
    {
        var months = unitMonths ?? siteModalityRule ?? siteAnyModalityRule ?? standardMonths ?? DefaultIntervalMonths;
        return months > 0 ? months : null;
    }

    public static DateOnly? NextDue(DateOnly? lastTested, int? months) =>
        lastTested is { } last && months is > 0 ? last.AddMonths(months.Value) : null;

    /// <summary>The <see cref="UnitDueState"/> name on <paramref name="today"/>.</summary>
    public static string StateOf(DateOnly? lastTested, int? months, DateOnly today, bool retired = false, bool paused = false)
    {
        if (retired) return UnitDueState.Retired;
        if (months is not > 0) return UnitDueState.NotScheduled;
        if (paused) return UnitDueState.Paused;
        if (lastTested is null) return UnitDueState.NeverTested;
        var due = NextDue(lastTested, months)!.Value;
        if (due < today) return UnitDueState.Overdue;
        return due <= today.AddDays(DueSoonDays) ? UnitDueState.DueSoon : UnitDueState.UpToDate;
    }
}
