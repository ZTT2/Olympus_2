using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// The manufacturer behind a make as people and catalogues write it ("GE HealthCare", "GE Medical Systems" and "GE" are one
/// brand, as are "Canon Medical Systems" and "Toshiba"). Suite override layers match on the brand, and formulas read it as
/// <c>{unit.brand}</c>, so a layer written for "GE" applies to a unit whose make is "GE HealthCare".
/// </summary>
public static class MakeNames
{
    // Words that only say what kind of company it is; they are dropped from the end of a make.
    private static readonly HashSet<string> CompanyWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "healthcare", "healthineers", "health", "medical", "systems", "system", "solutions", "inc", "inc.", "corp", "corp.",
        "corporation", "ltd", "ltd.", "llc", "gmbh", "co", "co.", "company", "international"
    };

    // Names that stand for another brand after the company words are gone.
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ge"] = "GE", ["gems"] = "GE", ["general electric"] = "GE", ["ge oec"] = "GE", ["oec"] = "GE",
        ["siemens"] = "Siemens",
        ["canon"] = "Canon", ["toshiba"] = "Canon",
        ["philips"] = "Philips",
        ["fujifilm"] = "Fujifilm", ["fuji"] = "Fujifilm", ["fujifilm sonosite"] = "Fujifilm", ["sonosite"] = "Fujifilm",
        ["hologic"] = "Hologic", ["samsung"] = "Samsung", ["samsung medison"] = "Samsung",
    };

    /// <summary>The brand of a make: company words dropped from the end, known aliases mapped ("GE HealthCare" → "GE"); empty for no make.</summary>
    public static string Brand(string? make)
    {
        var words = (make ?? string.Empty).Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 1 && CompanyWords.Contains(words[^1])) words.RemoveAt(words.Count - 1);
        var name = string.Join(' ', words);
        return Aliases.TryGetValue(name, out var brand) ? brand : name;
    }

    /// <summary>True when two makes are the same brand (case and spacing ignored).</summary>
    public static bool SameBrand(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && Brand(a).Norm() == Brand(b).Norm();
}
