using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// One reading of a signed test held against its phantom analysis (glossary: Phantom analysis validation): the test, the series, where on
/// the pages, what was measured, the value the physicist typed, the analysis' value, their difference (null for a text value) and whether
/// they agree (<see cref="PhantomValidation.Tolerance"/>).
/// </summary>
public sealed record PhantomCheck(string Test, string Source, string Table, string Row, string Column, string What, string Typed, string Analysed,
    double? Difference, bool Agrees);

/// <summary>
/// The admin validation of the phantom analyses (ADD-015 Phase 5; pure): what the analyses of a signed test's linked series would fill
/// (<see cref="PhantomReadingMap"/>), held against what the physicist typed in those cells. A cell nobody typed in is not compared.
/// </summary>
public static class PhantomValidation
{
    // the columns that place a row (the kVp row, the slice-width row, the technique, the transducer model) or say what was measured (the ultrasound pin
    // distances' targets): the typed values steer the plan as they did the test
    private static readonly HashSet<string> Placing = new(StringComparer.Ordinal) { "kvp", "sel", "technique", "horizT", "vertT", "model" };

    /// <summary>Two numbers agree within 1 (HU, mm, signal) or 3 % of the typed value, whichever is larger.</summary>
    public static double Tolerance(double typed) => Math.Max(1.0, 0.03 * Math.Abs(typed));

    /// <summary>The readings of test <paramref name="test"/> that <paramref name="sources"/> also measure, typed against analysed.</summary>
    public static IReadOnlyList<PhantomCheck> Compare(string test, IReadOnlyList<PhantomFillSource> sources, IReadOnlyList<SuitePage> pages,
        Func<string, string, string, int, string?> typed, CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(typed);
        culture ??= CultureInfo.CurrentCulture;
        var plan = PhantomReadingMap.Plan(sources, pages, (p, t, c, r) => Placing.Contains(c) ? typed(p, t, c, r) : null, culture);
        var checks = new List<PhantomCheck>();
        foreach (var cell in plan.Cells.Where(c => !Placing.Contains(c.ColumnId)))
        {
            if (typed(cell.PageId, cell.TableId, cell.ColumnId, cell.Row) is not { Length: > 0 } entered) continue;
            double? difference = null;
            bool agrees;
            if (Number(entered, culture) is { } t && Number(cell.New, culture) is { } a)
            {
                difference = a - t;
                agrees = Math.Abs(a - t) <= Tolerance(t);
            }
            else agrees = string.Equals(entered.Trim(), cell.New.Trim(), StringComparison.OrdinalIgnoreCase);
            checks.Add(new PhantomCheck(test, cell.Source, cell.TableLabel, cell.RowLabel, cell.ColumnLabel, cell.What, entered, cell.New, difference, agrees));
        }
        return checks;
    }

    /// <summary>The checks as CSV (invariant numbers), one line each after a header.</summary>
    public static string Csv(IEnumerable<PhantomCheck> checks)
    {
        ArgumentNullException.ThrowIfNull(checks);
        static string Q(string s) => "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        var lines = new List<string> { "Test,Series,Table,Row,Column,Measured,Typed,Analysed,Difference,Agrees" };
        lines.AddRange(checks.Select(c => string.Join(",", Q(c.Test), Q(c.Source), Q(c.Table), Q(c.Row), Q(c.Column), Q(c.What), Q(c.Typed), Q(c.Analysed),
            c.Difference is { } d ? d.ToString("0.###", CultureInfo.InvariantCulture) : string.Empty, c.Agrees ? "yes" : "no")));
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static double? Number(string text, CultureInfo culture) =>
        double.TryParse(text, NumberStyles.Float, culture, out var v) || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : null;
}
