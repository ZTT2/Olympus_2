using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>What was entered on the input pages that a test reads (Q11): it counts as a reading of that test.</summary>
public static class PageReadings
{
    /// <summary>
    /// True when <paramref name="values"/> (page keys, see <see cref="PageKeys"/>; calculated cells are never stored) holds an entered cell that
    /// is among <paramref name="reads"/>, or any entered cell when that is null.
    /// </summary>
    public static bool Entered(IEnumerable<KeyValuePair<string, string?>> values, IReadOnlyList<PageItemRead>? reads) =>
        values.Any(p => !string.IsNullOrWhiteSpace(p.Value) && PageKeys.TryParse(p.Key, out var key) && !key.IsRevision && (reads is null || reads.Any(r =>
            r.Page == key.Page && r.Table == key.Table && (r.WholeTable || r.Item == (key.Table is null ? key.Cell : key.Column)))));
}
