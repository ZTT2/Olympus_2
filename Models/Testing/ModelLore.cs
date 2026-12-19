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
/// comes from. <see cref="AfterYear"/> is set for a failure that only appears from that year of the unit's age on, with
/// <see cref="TestedEarlier"/> the units tested before that year that never failed it.
/// </summary>
public sealed record LoreLine(string TestName, int Failed, int Tested, int? AfterYear, string Text, int? TestedEarlier = null)
{
    /// <summary>The line's numbers in the order its text gives them: failed, tested, then the year and the earlier units for the age form.</summary>
    public IReadOnlyList<string> Numbers =>
        new int?[] { Failed, Tested, AfterYear, AfterYear is null ? null : TestedEarlier }.OfType<int>()
            .Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
}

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
                        $"{failedFrom} of {from.Count} units failed {name} after year {first} (none of the {before.Count} tested earlier).", before.Count));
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

    /// <summary>
    /// True when <paramref name="reworded"/> says what <paramref name="line"/> says: the test name verbatim, the line's numbers rebuilt from
    /// its fields (<see cref="LoreLine.Numbers"/>) in the same order and no others (digits in the test name do not count), "fail" and no
    /// "pass", and one sentence only. A reworded line that moves a number to another place (so "4 of 11 failed" cannot become "11 of 4")
    /// or adds a sentence keeps the rules' line.
    /// </summary>
    public static bool KeepsFacts(LoreLine line, string reworded)
    {
        if (string.IsNullOrWhiteSpace(reworded) || string.IsNullOrWhiteSpace(line.TestName)) return false;
        var at = reworded.IndexOf(line.TestName, StringComparison.Ordinal);
        if (at < 0) return false;
        var rest = reworded.Remove(at, line.TestName.Length);
        if (!NumbersIn(rest).SequenceEqual(line.Numbers, StringComparer.Ordinal)) return false;
        if (!Regex.IsMatch(rest, @"\bfail", RegexOptions.IgnoreCase) || Regex.IsMatch(rest, @"\bpass", RegexOptions.IgnoreCase)) return false;
        // One sentence: no ., ! or ? before the end and no line break.
        var body = rest.TrimEnd().TrimEnd('.', '!', '?', ')').TrimEnd();
        return !Regex.IsMatch(body, @"[.!?](?:\s|$)|[\r\n]");
    }
}
