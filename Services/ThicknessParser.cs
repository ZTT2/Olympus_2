using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Reads the free-text "Existing" barrier thickness, e.g. "1.5", "1.5 mm", "0.8 mm Pb", "1/16 in",
/// "1 1/2\"", "15 cm", "6 inch". A bare number is taken as mm. "Pb" (or "lead") directly after the unit marks the value
/// as a lead equivalent rather than a thickness of the barrier's own material. The rule is D126 (A15-02); the reader before
/// it is <see cref="LegacyThicknessParser"/>.
/// </summary>
public static partial class ThicknessParser
{
    // The number: an optional whole number before a fraction, then digits with a dot or comma decimal (ASCII digits only,
    // so nothing else reaches double parsing).
    [GeneratedRegex(@"^\s*(?:(?<whole>[0-9]+)\s+)?(?<num>[0-9]+(?:[.,][0-9]+)?|[.,][0-9]+)(?:\s*/\s*(?<den>[0-9]+))?",
        RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    // A unit word ("in." too) or an inch mark (", '', ″, ”). Whether a unit word stands on its own is checked after.
    [GeneratedRegex(@"\G\s*(?:(?<unit>mm|cm|m|inches|inch|in)(?<dot>\.)?|(?<unit>''|""|\u2033|\u201D))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnitPattern();

    // A foot mark (', ′, ’) after the number: feet are not read.
    [GeneratedRegex(@"\G\s*['\u2032\u2019]", RegexOptions.CultureInvariant)]
    private static partial Regex FootMark();

    private const string LeadToken = @"(?:pb|lead)(?:[\s-]*(?:equivalent|eq)\.?)?(?!\p{L})(?!-\p{L})";

    // The lead group directly after the unit: "Pb", "lead", "Pb eq", "PbEq", "Pb-eq", "lead equivalent", bare or in brackets.
    [GeneratedRegex(@"\G\s*(?:\(\s*" + LeadToken + @"\s*\)|\[\s*" + LeadToken + @"\s*\]|" + LeadToken + ")",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LeadGroup();

    // Letters starting with "pb" / "lead" directly after the unit that are not the lead group ("Pbx", "leaded", "lead-lined").
    [GeneratedRegex(@"\G\s*[\(\[]?\s*(?:pb|lead)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LeadStart();

    // Later in the text: any word starting with "pb" ("Pb", "PbE", "Pb-lined"), or "lead" (with its eq forms) as a word of
    // its own; "lead" inside a compound ("lead-lined") is not.
    [GeneratedRegex(@"(?<!\p{L})(?:pb|" + LeadToken + ")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LeadWord();

    /// <summary>
    /// The message for a letter or mark after the number that is no known unit ("8 CMU", "1.5 metres", "6'", "6 (in)"), or
    /// a "pb" / "lead" that isn't the lead group directly after the unit ("1.5 mm Pbx", "15 mm leaded glass",
    /// "1.5 mm concrete Pb", "1.5 mm gypsum, Pb-lined").
    /// </summary>
    public static string UnreadableUnit(string text) => $"can't read the unit in '{text.Trim()}'";

    /// <summary>The message for trailing text that holds another number ("1.5 mm Pb + 2 mm").</summary>
    public static string MoreThanOneNumber(string text) => $"more than one number in '{text.Trim()}'";

    /// <summary>The message for a number written with a thousands comma ("1,500 mm").</summary>
    public static string UnreadableNumber(string text) => $"can't read the number in '{text.Trim()}'";

    /// <summary>The message for any other text that isn't a thickness ("thick", "1 5").</summary>
    public static string NotAThickness(string text) => $"no thickness in '{text.Trim()}'";

    /// <inheritdoc cref="TryParse(string?, out double, out bool, out string?)"/>
    public static bool TryParse(string? text, out double millimetres, out bool isLeadEquivalent) =>
        TryParse(text, out millimetres, out isLeadEquivalent, out _);

    /// <summary>
    /// Reads <paramref name="text"/> (D126): the number (ASCII digits), then an optional unit (mm, cm, m, in, in., inch,
    /// inches, or an inch mark ", '', ″, ”) that a non-letter or the lead group must follow, then the optional lead group
    /// ("Pb", "lead", their "eq" / "equivalent" forms, bare or in brackets: the only thing that makes it a lead
    /// equivalent). A bare number is mm only when nothing but the lead group follows. False, with
    /// <paramref name="problem"/>, for a letter or mark that is no unit, a "pb" / "lead" that isn't the lead group, a foot
    /// mark, a thousands comma, trailing text holding another number, or text that isn't a thickness. Never throws.
    /// </summary>
    public static bool TryParse(string? text, out double millimetres, out bool isLeadEquivalent, out string? problem)
    {
        millimetres = 0;
        isLeadEquivalent = false;
        problem = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            problem = "no thickness entered";
            return false;
        }

        var number = NumberPattern().Match(text);
        if (!number.Success)
        {
            problem = NotAThickness(text);
            return false;
        }

        var numText = number.Groups["num"].Value;
        var comma = numText.IndexOf(',');
        if (comma >= 0 && numText.Length - comma - 1 == 3)
        {
            problem = UnreadableNumber(text);
            return false;
        }

        var position = number.Index + number.Length;
        var unit = UnitPattern().Match(text, position);
        var unitName = "";
        if (unit.Success)
        {
            var after = unit.Index + unit.Length;
            var word = char.IsLetter(unit.Groups["unit"].Value[0]);
            var isInch = unit.Groups["unit"].Value.StartsWith("in", StringComparison.OrdinalIgnoreCase);
            var standsAlone = !word || after >= text.Length || !char.IsLetter(text[after]) || LeadStart().Match(text, after).Success;
            if (standsAlone && (isInch || !unit.Groups["dot"].Success))
            {
                unitName = unit.Groups["unit"].Value.ToLowerInvariant();
                position = after;
            }
            else if (standsAlone && unit.Groups["dot"].Success)
            {
                // "mm." and the like: the unit without its dot; the dot is trailing text.
                unitName = unit.Groups["unit"].Value.ToLowerInvariant();
                position = after - 1;
            }
        }
        else if (FootMark().Match(text, position).Success)
        {
            problem = UnreadableUnit(text);
            return false;
        }

        var lead = LeadGroup().Match(text, position);
        if (lead.Success) position = lead.Index + lead.Length;
        else if (LeadStart().Match(text, position).Success)
        {
            problem = UnreadableUnit(text);
            return false;
        }

        var rest = text[position..];
        if (rest.Any(char.IsDigit))
        {
            problem = MoreThanOneNumber(text);
            return false;
        }

        // A bare number is mm only on its own (or with the lead group); a mark or word after it is no unit ("6 (in)").
        if ((unitName.Length == 0 && !string.IsNullOrWhiteSpace(rest)) || LeadWord().IsMatch(rest))
        {
            problem = UnreadableUnit(text);
            return false;
        }

        if (Parse(numText) is not { } num)
        {
            problem = NotAThickness(text);
            return false;
        }

        if (number.Groups["den"].Success)
        {
            if (Parse(number.Groups["den"].Value) is not { } den || den <= 0)
            {
                problem = NotAThickness(text);
                return false;
            }

            num /= den;
        }

        if (number.Groups["whole"].Success)
        {
            // "1 1/2" is a mixed number; "1 5" without a fraction is not a thickness.
            if (!number.Groups["den"].Success || Parse(number.Groups["whole"].Value) is not { } whole)
            {
                problem = NotAThickness(text);
                return false;
            }

            num += whole;
        }

        var factor = unitName switch
        {
            "cm" => 10.0,
            "m" => 1000.0,
            "" or "mm" => 1.0,
            _ => 25.4      // in, inch, inches and the inch marks
        };

        millimetres = num * factor;
        isLeadEquivalent = lead.Success;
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
        if (string.IsNullOrWhiteSpace(existing)) return new Additional(Math.Max(0, req), ShieldingMaterials.IsLead(material));
        if (!TryParse(existing, out var have, out var isLead)) return null;

        if (isLead && !ShieldingMaterials.IsLead(material))
            return requiredLead is { } pb ? new Additional(Math.Max(0, pb - have), true) : null;

        return new Additional(Math.Max(0, req - have), ShieldingMaterials.IsLead(material));
    }

    /// <summary>An ASCII number with a dot or comma decimal; null when it can't be read or isn't finite.</summary>
    private static double? Parse(string s) =>
        double.TryParse(s.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)
            ? d
            : null;
}
