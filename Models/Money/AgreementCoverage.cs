using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Money;

/// <summary>One test as the agreement sees it: the line that includes it, or why it is outside.</summary>
/// <param name="Line">The agreement line that covers the unit; null when none does.</param>
/// <param name="Outside">Why the test looks outside the agreement ("No line of the agreement covers this unit."), or null.</param>
public sealed record CoveredTest(int SessionId, int UnitId, string UnitLabel, string? Modality, DateTime Day, bool IsComplete, ServiceAgreement? Agreement, AgreementLine? Line, string? Outside);

/// <summary>
/// Which tests an agreement includes (Q30). A line for one unit comes before a line for its modality, and that before a line for any unit. A test beyond
/// the number of times a year is outside. It is a hint only: nothing is blocked, and the mark (<see cref="OutsideWork"/>) is set by a person.
/// </summary>
public static class AgreementCoverage
{
    public static AgreementLine? LineFor(ServiceAgreement agreement, int? unitId, string? modality) =>
        agreement.Lines.FirstOrDefault(l => l.Scope == AgreementScope.Unit && l.UnitId is not null && l.UnitId == unitId)
        ?? agreement.Lines.FirstOrDefault(l => l.Scope == AgreementScope.Modality && string.Equals(l.Modality, modality, StringComparison.OrdinalIgnoreCase))
        ?? agreement.Lines.FirstOrDefault(l => l.Scope == AgreementScope.Any);

    /// <summary>The agreement that counts for a site on a day: its own, then that of the nearest site group, the newest first.</summary>
    public static ServiceAgreement? ActiveFor(IEnumerable<ServiceAgreement> ofSite, DateTime day) =>
        ofSite.Where(a => a.IsActiveOn(day)).OrderBy(a => a.SiteId is null).ThenByDescending(a => a.GroupLevel).ThenByDescending(a => a.Start).FirstOrDefault();

    /// <summary>The tests of a site on a day, judged by the agreement of that day.</summary>
    public static List<CoveredTest> OfVisit(int siteId, DateTime day)
    {
        var agreement = ActiveFor(ServiceAgreements.ForSite(siteId), day);
        var (from, to) = agreement?.YearOf(day) ?? (day.Date, day.Date);
        var year = Tests(siteId, from, to);
        return year.Where(t => t.Day == day.Date)
            .Select(t => agreement is null ? new CoveredTest(t.Id, t.Unit, t.Label, t.Modality, t.Day, t.IsComplete, null, null, null) : Judge(agreement, t, year)).ToList();
    }

    internal static CoveredTest Judge(ServiceAgreement agreement, TestOfUnit test, IReadOnlyList<TestOfUnit> sameYear)
    {
        var line = LineFor(agreement, test.Unit, test.Modality);
        string? outside = null;
        if (line is null) outside = "No line of the agreement covers this unit.";
        else if (line.TimesPerYear is { } included)
        {
            var number = sameYear.Count(t => t.Unit == test.Unit && (t.Day < test.Day || (t.Day == test.Day && t.Id <= test.Id)));
            if (number > included) outside = $"The agreement includes {included} a year for this unit. This is number {number}.";
        }

        return new CoveredTest(test.Id, test.Unit, test.Label, test.Modality, test.Day, test.IsComplete, agreement, line, outside);
    }

    internal sealed record TestOfUnit(int Id, int Unit, string Label, string? Modality, DateTime Day, bool IsComplete);

    private static List<TestOfUnit> Tests(int siteId, DateTime from, DateTime to) =>
        Db.Query($"""
                  SELECT t.ID, u.ID, u.Modality, u.Make, u.Model, u.Room, t.TestDate, t.Status FROM TestSessions t JOIN Units u ON u.ID = t.UnitID
                  WHERE CAST(u.SiteID AS INTEGER) = $s AND t.TestDate >= $a AND t.TestDate < $b AND t.Status IN ($complete, $draft) AND {LiveRecords.Unit("u")}
                  ORDER BY t.TestDate, t.ID
                  """,
            r => new TestOfUnit(r.GetInt32(0), r.GetInt32(1), Label(r.Str(2), r.Str(3), r.Str(4), r.Str(5)), r.Str(2), r.Date(6)?.Date ?? DateTime.MinValue, r.Str(7) == TestSession.Complete),
            ("$s", siteId), ("$a", from.ToIsoDay()), ("$b", to.AddDays(1).ToIsoDay()), ("$complete", TestSession.Complete), ("$draft", TestSession.Draft));

    /// <summary>"CT · GE Revolution · Room 2".</summary>
    internal static string Label(string? modality, string? make, string? model, string? room) =>
        string.Join(" · ", new[] { modality, string.Join(' ', new[] { make, model }.Where(p => !string.IsNullOrWhiteSpace(p))), room }.Where(p => !string.IsNullOrWhiteSpace(p)));
}
