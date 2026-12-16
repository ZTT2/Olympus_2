using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Money;

/// <summary>When a maker's support ends, and who says so. A source may give a year only.</summary>
/// <param name="Text">"31 Dec 2028" or "2028", as the source gives it.</param>
public sealed record SupportEnd(int Year, DateTime? Day, string Text, string Source);

/// <summary>The completed tests of a unit and how many failed, and its service calls, in one period of 12 months.</summary>
public sealed record FailureYear(int Tests, int Failed, int ServiceCalls);

/// <summary>The last 12 months beside the 12 before them.</summary>
public sealed record FailureTrend(FailureYear Before, FailureYear Last)
{
    /// <summary>"More failures", "Fewer failures", "No change", or "Not enough tests" when one of the periods has no completed test.</summary>
    public string Text
    {
        get
        {
            if (Before.Tests == 0 || Last.Tests == 0) return "Not enough tests";
            var (a, b) = (Last.Failed * Before.Tests, Before.Failed * Last.Tests);   // the two shares, compared without rounding
            return a > b ? "More failures" : a < b ? "Fewer failures" : "No change";
        }
    }

    public string Detail => $"{Of(Last)}, before {Of(Before)}";

    private static string Of(FailureYear y) => y.Tests == 0 ? "no tests" : $"{y.Failed} of {y.Tests}";
}

/// <summary>One unit of the capital planning report.</summary>
/// <param name="AgeSource">What the age counts from: "installed", "made", or empty when neither date is known.</param>
/// <param name="ReplaceByRule">Where the year comes from, in words: a person's reason, or the end of support.</param>
public sealed record CapitalPlanUnit(int UnitId, int SiteId, string SiteName, string Modality, string MakeModel, string? SerialNumber, string? Room, DateTime? Since, string AgeSource, int? AgeYears,
    SupportEnd? Support, FailureTrend Trend, int? ReplaceByYear, string ReplaceByRule, bool SetByStaff)
{
    public const string NotKnown = "Not known";

    public string AgeText => AgeYears is not { } years ? NotKnown : years == 0 ? $"Less than 1 year ({AgeSource} {Since!.Value.Year})" : $"{years.Plural("year")} ({AgeSource} {Since!.Value.Year})";
    public string SupportText => Support?.Text ?? NotKnown;
    public string ReplaceByText => ReplaceByYear?.ToString(CultureInfo.InvariantCulture) ?? NotKnown;
}

/// <summary>
/// The capital planning report (Q94): the units in use of a site, or of every site in a site group, with their age, end of support, failure trend
/// and replace-by year. Every value comes from a record or a person and says which; what nobody knows reads "Not known".
/// </summary>
public sealed record CapitalPlan(string Name, DateTime Today, IReadOnlyList<CapitalPlanUnit> Units)
{
    /// <summary>The reference model field with the end of the maker's support.</summary>
    public const string SupportField = "endOfSupport";

    public const string NoRule = "The end of support is not known, and nobody has set a year.";

    /// <summary>The units to replace in or before <paramref name="year"/>.</summary>
    public int DueBy(int year) => Units.Count(u => u.ReplaceByYear <= year);

    public static CapitalPlan Build(string name, IReadOnlyCollection<int> siteIds, DateTime today)
    {
        if (!PriceAccess.IsStaff) return new CapitalPlan(name, today, []);
        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is { } id && siteIds.Contains(id)).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);
        var units = EquipmentManager.GetUnits().Where(u => u.SiteID is { } s && sites.ContainsKey(s) && u.RetiredDate is null && u.id is not null).ToList();
        var plans = ReplacementPlans.All();
        var models = ReferenceDataManager.GetReferenceModels().Where(m => m.Id is not null).ToDictionary(m => m.Id!.Value);
        var trends = Trends(today);
        return new CapitalPlan(name, today, units.Select(u =>
            {
                var plan = plans.GetValueOrDefault(u.id!.Value);
                var support = SupportOf(plan, u.ReferenceModelID is { } m ? models.GetValueOrDefault(m) : null);
                var (year, rule, byStaff) = ReplaceBy(plan, support);
                var (since, source) = u.InstallDate is { } installed ? (installed, "installed") : u.ManufactureDate is { } made ? ((DateTime?)made, "made") : (null, string.Empty);
                return new CapitalPlanUnit(u.id.Value, u.SiteID!.Value, sites[u.SiteID.Value], u.Modality ?? string.Empty, $"{u.Make} {u.Model}".Trim(), u.SerialNumber, u.Room, since, source,
                    since is { } from ? WholeYears(from, today) : null, support, trends.GetValueOrDefault(u.id.Value) ?? new FailureTrend(new(0, 0, 0), new(0, 0, 0)), year, rule, byStaff);
            })
            .OrderBy(u => u.SiteName, StringComparer.CurrentCultureIgnoreCase).ThenBy(u => u.ReplaceByYear ?? int.MaxValue).ThenBy(u => u.Modality, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(u => u.MakeModel, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    internal static int WholeYears(DateTime from, DateTime to)
    {
        var years = to.Year - from.Year;
        return Math.Max(0, from.Date > to.Date.AddYears(-years) ? years - 1 : years);
    }

    /// <summary>What staff typed comes before the reference data.</summary>
    internal static SupportEnd? SupportOf(ReplacementPlan? plan, ReferenceModel? model)
    {
        if (plan?.EndOfSupport is { } day) return new SupportEnd(day.Year, day, MoneyText.Day(day), plan.EndOfSupportSource ?? "Typed by staff");
        return model is null ? null : ParseSupport(model[SupportField], $"Reference data: {model.DisplayName}");
    }

    /// <summary>A day ("2028-12-31") or a year ("2028"); null for anything else, so no guess is made from other text.</summary>
    internal static SupportEnd? ParseSupport(string? text, string source)
    {
        text = text?.Trim();
        if (DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return new SupportEnd(day.Year, day, MoneyText.Day(day), source);
        return text?.Length == 4 && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year is >= 1950 and <= 2200 ? new SupportEnd(year, null, text, source) : null;
    }

    internal static (int? Year, string Rule, bool ByStaff) ReplaceBy(ReplacementPlan? plan, SupportEnd? support) =>
        plan?.ReplaceByYear is { } set ? (set, $"Set by staff: {plan.ReplaceByReason}", true)
        : support is not null ? (support.Year, "The year the maker's support ends", false)
        : (null, NoRule, false);

    private static Dictionary<int, FailureTrend> Trends(DateTime today)
    {
        var (middle, first) = (today.Date.AddYears(-1), today.Date.AddYears(-2));
        bool IsLast(DateTime d) => d > middle;
        var tests = Db.Query("SELECT UnitID, TestDate, OverallResult FROM TestSessions WHERE Status = $c AND TestDate > $a", r => (Unit: r.Int(0), Day: r.Date(1), Result: r.Str(2)),
            ("$c", TestSession.Complete), ("$a", first.ToIsoDay())).Where(t => t is { Unit: not null, Day: not null } && t.Day!.Value.Date > first && t.Day.Value.Date <= today.Date).ToLookup(t => t.Unit!.Value);
        var calls = Db.Query("SELECT UnitID, OpenedDate FROM ServiceCalls WHERE OpenedDate > $a", r => (Unit: r.Int(0), Day: r.Date(1)), ("$a", first.ToIsoDay()))
            .Where(c => c is { Unit: not null, Day: not null } && c.Day!.Value.Date > first && c.Day.Value.Date <= today.Date).ToLookup(c => c.Unit!.Value);
        FailureYear Year(int unit, bool last) => new(tests[unit].Count(t => IsLast(t.Day!.Value.Date) == last), tests[unit].Count(t => IsLast(t.Day!.Value.Date) == last && t.Result == TestStatus.Fail),
            calls[unit].Count(c => IsLast(c.Day!.Value.Date) == last));
        return tests.Select(t => t.Key).Union(calls.Select(c => c.Key)).ToDictionary(u => u, u => new FailureTrend(Year(u, false), Year(u, true)));
    }
}
