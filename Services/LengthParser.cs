using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Olympus_2.Services;

/// <summary>
/// Reads a real-world length typed for the Set Scale tool and returns metres: "3.5", "3.5 m", "350 cm",
/// "3500 mm", "12 ft", "12'", "12' 6\"", "12 ft 6 in", "6 in", "6\"". A bare number is metres.
/// A comma is accepted as the decimal separator.
/// </summary>
public static partial class LengthParser
{
    private const double MetresPerFoot = 0.3048;
    private const double MetresPerInch = 0.0254;

    [GeneratedRegex(@"^\s*(?<num>\d+(?:[.,]\d+)?|[.,]\d+)\s*(?<unit>mm|cm|m|metres?|meters?|ft|feet|foot|'|in(?:ch(?:es)?)?|"")?\s*(?:(?<in>\d+(?:[.,]\d+)?|[.,]\d+)\s*(?:in(?:ch(?:es)?)?|"")?\s*)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    /// <summary>The length in metres, or null when the text isn't a positive length.</summary>
    public static double? ParseMetres(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = Pattern().Match(text);
        if (!m.Success) return null;

        var value = Parse(m.Groups["num"].Value);
        var unit = m.Groups["unit"].Value.ToLowerInvariant();
        var isFeet = unit is "ft" or "feet" or "foot" or "'";

        // Trailing inches are only allowed after feet (12' 6").
        if (m.Groups["in"].Success && !isFeet) return null;

        double metres = unit switch
        {
            "mm" => value / 1000,
            "cm" => value / 100,
            "ft" or "feet" or "foot" or "'" => value * MetresPerFoot,
            "in" or "inch" or "inches" or "\"" => value * MetresPerInch,
            _ => value
        };
        if (m.Groups["in"].Success) metres += Parse(m.Groups["in"].Value) * MetresPerInch;
        return metres > 0 ? metres : null;
    }

    private static double Parse(string s) =>
        double.Parse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
}
