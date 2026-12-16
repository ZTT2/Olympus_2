using System.Collections.Generic;

namespace Olympus_2.Models;

/// <summary>The units and sites whose tests, follow-ups, QC, shielding and dose reports the Dashboard's charts count when a site group is chosen.</summary>
public sealed record ChartHistory(IReadOnlySet<int> Units, IReadOnlySet<int> Sites);

/// <summary>The tests of a <see cref="ChartHistory"/>; none (null) counts everything. The ids are numbers of this database, so they go in the SQL as they are.</summary>
internal static class ChartHistoryFilter
{
    public static bool HasUnit(this ChartHistory? history, int? unit) => history is null || unit is { } id && history.Units.Contains(id);

    public static string UnitsSql(this ChartHistory? history, string column) => In(history?.Units, column);

    public static string SitesSql(this ChartHistory? history, string column) => In(history?.Sites, column);

    private static string In(IReadOnlySet<int>? ids, string column) => ids is null ? "1 = 1" : $"CAST({column} AS INTEGER) IN ({string.Join(",", ids)})";
}
