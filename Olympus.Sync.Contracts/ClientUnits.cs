namespace Olympus.Sync.Contracts;

/// <summary><c>GET /client/units</c> answer: every unit of the account's sites, by site name then most urgent first.</summary>
public sealed record ClientUnitsResponse(DateOnly Today, IReadOnlyList<ClientUnitSummary> Units);

/// <summary>One unit in the units list. <see cref="State"/> is one of the <see cref="UnitDueState"/> names.</summary>
public sealed record ClientUnitSummary(string UnitUid, string SiteUid, string SiteName, string Label, string? Modality, string? Room,
    string? SerialNumber, string State, DateOnly? LastTested, DateOnly? NextDue);

/// <summary>
/// <c>GET /client/units/{uid}</c> answer: the unit, its details, the interval that applies (months; null: not scheduled) and
/// its completed tests, newest first, at most <see cref="MaxTests"/>.
/// </summary>
public sealed record ClientUnitDetail(DateOnly Today, ClientUnitSummary Unit, string? Make, string? Model, string? Department, string? LocalId,
    string? ServiceStatus, int? IntervalMonths, IReadOnlyList<ClientUnitTest> Tests)
{
    public const int MaxTests = 20;
}

/// <summary>One completed test session of a unit.</summary>
public sealed record ClientUnitTest(string SessionUid, DateOnly? TestDate, string? TestType, string? ProtocolName, string? OverallResult);

/// <summary>
/// The client's own date for due states: the browser sends <c>?today=yyyy-MM-dd</c> (its local date). Every time zone's date
/// is within one day of the UTC date, so a date further off is refused; with none the service uses the UTC date.
/// </summary>
public static class ClientDate
{
    public const string QueryName = "today";
    public const string Format = "yyyy-MM-dd";
    public const int MaxSkewDays = 1;

    /// <summary>The date to use, or null when <paramref name="sent"/> is not a date within <see cref="MaxSkewDays"/> of <paramref name="utcToday"/>.</summary>
    public static DateOnly? Resolve(string? sent, DateOnly utcToday)
    {
        if (string.IsNullOrEmpty(sent)) return utcToday;
        if (!DateOnly.TryParseExact(sent, Format, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None,
                out var date)) return null;
        return Math.Abs(date.DayNumber - utcToday.DayNumber) <= MaxSkewDays ? date : null;
    }
}
