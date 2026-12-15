using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Lists;

namespace Olympus_2.Models.Testing;

/// <summary>
/// The Performance lists' "average results by test" table as a list (QOL Q3, Q54): the columns the page shows, a row per test. The
/// page's lists give it to <c>ListTools.Source</c> so Ctrl+C copies and Ctrl+P prints them.
/// </summary>
public sealed class TestAverageList(string title, Func<IEnumerable<TestAverage>> tests, Func<IReadOnlyList<string>>? filters = null) : IListSnapshotSource
{
    public static readonly string[] Headers = ["Test", "Limits", "Average", "Std dev", "Range", "Units", "Within limits"];

    public static IEnumerable<string?[]> Rows(IEnumerable<TestAverage> tests) => tests.Select(t => new string?[]
    {
        t.DisplayName, t.LimitText, t.MeanText, t.StandardDeviationText, t.RangeText, t.Units.ToString(System.Globalization.CultureInfo.CurrentCulture),
        t.PassRateText
    });

    public ListSnapshot? SnapshotList(IReadOnlyList<object> selected)
    {
        var chosen = selected.OfType<TestAverage>().ToList();
        var list = ListSnapshot.Of(title, Headers, Rows(chosen.Count > 0 ? chosen : tests().ToList()));
        return new ListSnapshot(list.Title, list.Headers, list.Rows) { Filters = filters?.Invoke() ?? [] };
    }
}
