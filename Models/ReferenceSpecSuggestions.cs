using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>
/// Which stored test results measure a reference field (RES.12): the field's key, the unit of measure the result must carry and the
/// words its test name must hold (all of them, case ignored). Kept small and explicit, so a suggestion never comes from a look-alike
/// test.
/// </summary>
public sealed record ResultFieldRule(string FieldKey, string ResultUnit, params string[] NameWords)
{
    public bool Matches(ResultPoint point) =>
        point.Value is not null &&
        string.Equals(Normalise(point.Unit), Normalise(ResultUnit), StringComparison.OrdinalIgnoreCase) &&
        NameWords.All(w => point.TestName.Contains(w, StringComparison.OrdinalIgnoreCase));

    private static string Normalise(string? unit) => (unit ?? string.Empty).Replace(" ", "").Replace("²", "2").Trim();
}

/// <summary>A value proposed for an empty reference field from our own signed tests (RES.12): the median, with count and range.</summary>
public sealed record SpecSuggestion(string Key, string Label, string Value, string? Unit, int Results, int Units, double Min, double Max)
{
    /// <summary>"Median of 12 results on 4 units · range 3.1–3.6 mm".</summary>
    public string Detail
    {
        get
        {
            var culture = CultureInfo.CurrentCulture;
            var unit = string.IsNullOrWhiteSpace(Unit) ? "" : " " + Unit;
            var range = Min.Equals(Max) ? Min.ToString("G6", culture) : $"{Min.ToString("G6", culture)}–{Max.ToString("G6", culture)}";
            return $"Median of {Results.Plural("result")} on {Units.Plural("unit")} · range {range}{unit}";
        }
    }

    /// <summary>The note stored with the accepted value's source.</summary>
    public string SourceNote => $"{Results.Plural("result")} on {Units.Plural("unit")}";
}

/// <summary>
/// Suggest specs from our own results (RES.12): for an empty field that a test measures (<see cref="Rules"/>), the median of the
/// completed (signed) test results of the model's units, shown with how many results and units and their range. The user accepts or
/// skips each one; an accepted value is recorded with the source <see cref="FieldSourceKind.Results"/>.
/// </summary>
public static class ReferenceSpecSuggestions
{
    /// <summary>The fields a test measures directly, and how its results are recognised.</summary>
    public static readonly IReadOnlyList<ResultFieldRule> Rules =
    [
        // Gamma camera NEMA NU 1 performance (measured as the spec sheet states it)
        new("intrinsicResolution", "mm", "intrinsic", "resolution"),
        new("uniformityUfov", "%", "integral", "UFOV"),
        new("uniformityCfov", "%", "integral", "CFOV"),
        new("diffUniformity", "%", "differential", "uniformity"),
        new("energyResolution", "%", "energy resolution"),
        new("systemResolution", "mm", "system", "resolution"),
        // Display monitors
        new("maxLuminance", "cd/m²", "max", "luminance"),
        // CT: CTDIw per 100 mAs in the head and body phantoms
        new("ctdiHead", "mGy", "CTDIw", "head", "100 mAs"),
        new("ctdiBody", "mGy", "CTDIw", "body", "100 mAs")
    ];

    /// <summary>
    /// The suggestions for the empty fields among <paramref name="fields"/> (<paramref name="filled"/> gives each field's value) from
    /// <paramref name="points"/> (completed test results of the model's units). A field with no matching result gets none.
    /// </summary>
    public static List<SpecSuggestion> Suggest(IEnumerable<ReferenceField> fields, IReadOnlyDictionary<string, string?> filled,
        IReadOnlyList<ResultPoint> points)
    {
        var suggestions = new List<SpecSuggestion>();
        foreach (var field in fields)
        {
            if (!string.IsNullOrWhiteSpace(filled.GetValueOrDefault(field.Key))) continue;
            var rule = Rules.FirstOrDefault(r => string.Equals(r.FieldKey, field.Key, StringComparison.OrdinalIgnoreCase));
            if (rule is null) continue;
            var matched = points.Where(rule.Matches).ToList();
            if (matched.Count == 0) continue;
            var values = matched.Select(p => p.Value!.Value).OrderBy(v => v).ToList();
            var decimals = Math.Clamp(matched.Max(p => p.Decimals), 0, 4);
            var median = Math.Round(Median(values), decimals, MidpointRounding.AwayFromZero);
            suggestions.Add(new SpecSuggestion(field.Key, field.DisplayLabel, median.ToString(CultureInfo.InvariantCulture), field.Unit,
                matched.Count, matched.Select(p => p.UnitId).Distinct().Count(), values[0], values[^1]));
        }
        return suggestions;
    }

    /// <summary>The middle value of sorted values (the mean of the two middle ones for an even count).</summary>
    public static double Median(IReadOnlyList<double> sorted) =>
        sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
}
