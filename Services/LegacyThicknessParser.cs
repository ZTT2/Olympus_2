using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Olympus_2.Services;

/// <summary>
/// The thickness-text reader as it was before the rule of D124 (A15-02), kept only to find saved text the rule reads
/// differently ("thickness text re-read", <see cref="ThicknessTextReview"/>). Never used to calculate. It took a unit
/// that merely starts a word ("8 CMU" as 8 cm, "1.5 metres" as 1.5 m) and "Pb" or "lead" anywhere in the text.
/// </summary>
internal static partial class LegacyThicknessParser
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

    private static double Parse(string s) =>
        double.Parse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
}
