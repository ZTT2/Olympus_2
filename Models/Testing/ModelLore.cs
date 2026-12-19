using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>A unit as the model lore counts it: its id and the date its age is counted from (install, else manufacture).</summary>
public sealed record LoreUnit(int UnitId, DateTime? Since);

/// <summary>
/// One line of model lore (glossary "Model lore"): what the practice's own findings say about a make and model, with the counts it
/// comes from. <see cref="AfterYear"/> is set for a failure that only appears from that year of the unit's age on.
/// </summary>
public sealed record LoreLine(string TestName, int Failed, int Tested, int? AfterYear, string Text);

/// <summary>
/// Model lore (B4.18): per make and model, a few lines from the practice's own completed tests, for example "4 of 11 units failed
/// Head Coil SNR after year 6". Rules only: every number comes from counting stored results (the Claude assistant may reword a line
/// afterwards, <see cref="Services.Assistant.ModelLoreReader"/>, but never supplies a number). Pure; <see cref="ModelLoreStore"/>
/// reads the units and results.
/// <para>
/// A unit counts once per test: <b>tested</b> when it has a Pass or Fail result for the test, <b>failed</b> when any such result failed.
/// A test makes a line when at least <see cref="MinFailed"/> units failed it out of at least <see cref="MinTested"/> tested (so one
/// unlucky unit is not "lore"). The age form ("after year N") is used when every failure happened in year N or later of a unit's age
/// (N is the earliest failing age, at least 1) and at least <see cref="MinTested"/> units were tested from year N on while some unit
/// tested before year N never failed it; the counts then cover the units tested from year N on.
/// </para>
/// </summary>
public static class ModelLore
{
    public const int MinTested = 3;
    public const int MinFailed = 2;
    public const int MaxLines = 3;

    /// <summary>The lines for one make and model, the most telling first (highest failed share, then most units).</summary>
    public static IReadOnlyList<LoreLine> Build(IReadOnlyCollection<LoreUnit> units, IEnumerable<ResultPoint> results, int maxLines = MaxLines)
    {
        var since = units.ToDictionary(u => u.UnitId, u => u.Since);
        var lines = new List<LoreLine>();
        var judged = results.Where(r => since.ContainsKey(r.UnitId) && r.Status is TestStatus.Pass or TestStatus.Fail)
            .GroupBy(r => r.TestName.Trim(), StringComparer.CurrentCultureIgnoreCase);
        foreach (var test in judged)
        {
            var perUnit = test.GroupBy(r => r.UnitId)
                .Select(g => g.Select(r => (Age: AgeOf(since[r.UnitId], r.Date), Failed: r.Status == TestStatus.Fail)).ToList()).ToList();
            var tested = perUnit.Count;
            var failed = perUnit.Count(rows => rows.Any(r => r.Failed));
            if (tested < MinTested || failed < MinFailed) continue;

            var name = test.First().TestName.Trim();
            var failAges = perUnit.SelectMany(rows => rows.Where(r => r.Failed)).Select(r => r.Age).ToList();
            if (failAges.All(a => a is not null) && failAges.Min() is { } first and >= 1)
            {
                var from = perUnit.Where(rows => rows.Any(r => r.Age >= first)).ToList();
                var before = perUnit.Where(rows => rows.Any(r => r.Age < first) && !rows.Any(r => r.Age < first && r.Failed)).ToList();
                var failedFrom = from.Count(rows => rows.Any(r => r.Failed));
                if (from.Count >= MinTested && failedFrom >= MinFailed && before.Count > 0)
                {
                    lines.Add(new LoreLine(name, failedFrom, from.Count, first,
                        $"{failedFrom} of {from.Count} units failed {name} after year {first} (none of the {before.Count} tested earlier)."));
                    continue;
                }
            }

            lines.Add(new LoreLine(name, failed, tested, null, $"{failed} of {tested} units failed {name}."));
        }

        return lines.OrderByDescending(l => (double)l.Failed / l.Tested).ThenByDescending(l => l.Tested)
            .ThenBy(l => l.TestName, StringComparer.CurrentCultureIgnoreCase).Take(maxLines).ToList();
    }

    /// <summary>Whole years of the unit's age on <paramref name="date"/>; null when its start date is not known or later than the date.</summary>
    public static int? AgeOf(DateTime? since, DateTime date)
    {
        if (since is not { } s || s.Date > date.Date) return null;
        var years = date.Year - s.Year - (s.Date.AddYears(date.Year - s.Year) > date.Date ? 1 : 0);
        return Math.Max(0, years);
    }

    /// <summary>The numbers in a text, as written ("4 of 11 … year 6" gives 4, 11, 6): what a rewording must keep.</summary>
    public static IReadOnlyList<string> NumbersIn(string text) =>
        Regex.Matches(text, @"\d+(?:[.,]\d+)?").Select(m => m.Value.Replace(',', '.')).ToList();

    /// <summary>True when <paramref name="reworded"/> has exactly the numbers of <paramref name="original"/>, in any order.</summary>
    public static bool KeepsNumbers(string original, string reworded) =>
        NumbersIn(original).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(NumbersIn(reworded).OrderBy(n => n, StringComparer.Ordinal));
}
