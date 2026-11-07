using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Olympus_2.Services;

/// <summary>
/// Reads the free-text "Existing" barrier thickness, e.g. "1.5", "1.5 mm", "0.8 mm Pb", "1/16 in",
/// "1 1/2\"", "15 cm", "6 inch". A bare number is taken as mm. "Pb" (or "lead") marks the value as a
/// lead equivalent rather than a thickness of the barrier's own material.
/// </summary>
public static partial class ThicknessParser
{
    [GeneratedRegex(@"^\s*(?:(?<whole>\d+)\s+)?(?<num>\d+(?:[.,]\d+)?|[.,]\d+)(?:\s*/\s*(?<den>\d+))?\s*(?<unit>mm|cm|m|in(?:ch(?:es)?)?|""|'')?\s*(?<pb>pb|lead)?",
        RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    public static bool TryParse(string? text, out double millimetres, out bool isLeadEquivalent)
    {
        millimetres = 0;
        isLeadEquivalent = false;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var m = Pattern().Match(text);
        if (!m.Success) return false;

        var num = Parse(m.Groups["num"].Value);
        if (m.Groups["den"].Success)
        {
            var den = Parse(m.Groups["den"].Value);
            if (den <= 0) return false;
            num /= den;
        }

        if (m.Groups["whole"].Success)
        {
            // "1 1/2" is a mixed number; "1 5" without a fraction is not a thickness.
            if (!m.Groups["den"].Success) return false;
            num += Parse(m.Groups["whole"].Value);
        }

        var factor = m.Groups["unit"].Value.ToLowerInvariant() switch
        {
            "cm" => 10.0,
            "m" => 1000.0,
            "\"" or "''" or "in" or "inch" or "inches" => 25.4,
            _ => 1.0
        };

        millimetres = num * factor;
        isLeadEquivalent = m.Groups["pb"].Success ||
                           text.Contains("Pb", StringComparison.Ordinal) ||
                           text.Contains("lead", StringComparison.OrdinalIgnoreCase);
        return true;
    }

    /// <summary>Additional shielding needed on top of what is already in the barrier.</summary>
    /// <param name="Millimetres">mm to add, never negative.</param>
    /// <param name="InLead">True when the existing value was a lead equivalent, so the answer is mm Pb.</param>
    public readonly record struct Additional(double Millimetres, bool InLead);

    /// <summary>
    /// max(0, required − existing). A blank existing value counts as none; a lead-equivalent existing
    /// value (e.g. "0.8 mm Pb") is compared with the required lead equivalent. Returns null when there
    /// is no requirement or the existing text cannot be read.
    /// </summary>
    public static Additional? AdditionalNeeded(string? existing, double? required, double? requiredLead, string? material)
    {
        if (required is not { } req) return null;
        if (string.IsNullOrWhiteSpace(existing)) return new Additional(Math.Max(0, req), material == "Lead");
        if (!TryParse(existing, out var have, out var isLead)) return null;

        if (isLead && material != "Lead")
            return requiredLead is { } pb ? new Additional(Math.Max(0, pb - have), true) : null;

        return new Additional(Math.Max(0, req - have), material == "Lead");
    }

    private static double Parse(string s) =>
        double.Parse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
}
