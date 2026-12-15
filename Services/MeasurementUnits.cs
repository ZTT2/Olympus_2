using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Services;

/// <summary>What a meter file import does with a value whose file unit and field unit are compared.</summary>
public enum UnitFit
{
    /// <summary>Fill the value as it is: the units are the same (or synonyms), or only one side has a unit.</summary>
    Fill,
    /// <summary>Same quantity, another prefix: move the decimal point by <see cref="UnitCheck.Shift"/> places.</summary>
    Convert,
    /// <summary>Not filled: different quantities (mGy/s and mGy/min), another unit system (mrem and mSv) or a unit not recognised.</summary>
    Refuse
}

/// <summary>
/// The result of comparing two measurement units: what to do, the power of ten to multiply by for
/// <see cref="UnitFit.Convert"/>, and for some refusals a reason ("unit not recognised", "different unit system").
/// </summary>
public readonly record struct UnitCheck(UnitFit Fit, int Shift = 0, string? Reason = null);

/// <summary>
/// Measurement units of meter readings (not a "unit" of equipment): synonyms (kVp = kV, "mm Al" = mmAl, u / µ / μ,
/// hr / hour = h, sec = s, msec = ms, min / minute, "per hour") and prefix families of one quantity: nGy … Gy, µSv … Sv,
/// (with cGy, dGy), µR … R, mrem … rem, mrad … rad, each also per s, per min and per h; dose-area (Gy·cm², µGy·m²) and dose-length
/// (mGy·cm); ns … s; V, kV; µA … A; µAs … As. A value moves between prefixes only by a power of ten in
/// <see cref="decimal"/>, never by a double multiply, so 2.01 mGy into a µGy field is exactly 2010. Prefix letters
/// are never case-folded (MGy is not mGy). Finding A14-15.
/// </summary>
public static class MeasurementUnits
{
    public const string NotRecognised = "unit not recognised";
    public const string OtherSystem = "different unit system";

    private sealed record Known(string Quantity, int Exponent, int PrefixLength);

    private static readonly Dictionary<string, Known> KnownUnits = Build();

    private static Dictionary<string, Known> Build()
    {
        var units = new Dictionary<string, Known>(StringComparer.Ordinal);
        void Family(string quantity, params (string Prefix, int Exponent)[] prefixes)
        {
            foreach (var (prefix, exponent) in prefixes) units[prefix + quantity] = new(quantity, exponent, prefix.Length);
        }

        (string, int)[] small = { ("n", -9), ("µ", -6), ("m", -3), ("", 0) };
        var withCenti = small.Append(("c", -2)).Append(("d", -1)).ToArray();
        foreach (var dose in new[] { "Gy", "Sv", "R", "rem", "rad" })
        foreach (var per in new[] { "", "/s", "/min", "/h" })
            Family(dose + per, dose is "Gy" or "Sv" ? withCenti : small);
        // Dose-area product (Gy·m²) and dose-length product (Gy·m): the dose prefix plus the length prefix (twice for area).
        foreach (var (length, lengthExponent) in new[] { ("mm", -3), ("cm", -2), ("dm", -1), ("m", 0) })
        foreach (var (prefix, exponent) in withCenti)
        {
            units[prefix + "Gy·" + length + "²"] = new("Gy·m²", exponent + 2 * lengthExponent, prefix.Length);
            units[prefix + "Gy·" + length] = new("Gy·m", exponent + lengthExponent, prefix.Length);
        }
        Family("s", small);
        Family("A", ("µ", -6), ("m", -3), ("", 0));
        Family("As", ("µ", -6), ("m", -3), ("", 0));
        Family("V", ("", 0), ("k", 3));
        Family("min", ("", 0));
        Family("h", ("", 0));
        Family("mmAl", ("", 0));
        Family("mmCu", ("", 0));
        return units;
    }

    // Spelled-out or abbreviated time units, read case-insensitively; the milli and micro forms only with a lower-case prefix.
    private static readonly Dictionary<string, string> TimeWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sec"] = "s", ["secs"] = "s", ["second"] = "s", ["seconds"] = "s",
        ["min"] = "min", ["mins"] = "min", ["minute"] = "min", ["minutes"] = "min",
        ["h"] = "h", ["hr"] = "h", ["hrs"] = "h", ["hour"] = "h", ["hours"] = "h",
    };

    private static string TimeWord(string text)
    {
        if (TimeWords.TryGetValue(text, out var time)) return time;
        foreach (var (prefix, canonical) in new[] { ("m", "ms"), ("u", "µs"), ("µ", "µs") })
            if (text.Length > 1 && text.StartsWith(prefix, StringComparison.Ordinal) &&
                TimeWords.TryGetValue(text[1..], out var rest) && rest == "s") return canonical;
        return text;
    }

    /// <summary>
    /// The unit in one spelling: spaces dropped, μ (Greek mu) and a leading u read as µ, kVp read as kV, "per" read as
    /// "/", time words (hr, hours, sec, msec, mins …) shortened, and a dose-area or dose-length unit written Gy·cm² or
    /// mGy·cm whatever its separator (·, *, ., space) and power (², 2, ^2).
    /// </summary>
    public static string Normalize(string? unit)
    {
        var text = (unit ?? "").Trim().Trim('(', ')', '[', ']').Trim().Replace('μ', 'µ').Replace('⋅', '·');
        text = Regex.Replace(text, @"\s*\bper\b\s*", "/", RegexOptions.IgnoreCase);
        var product = Regex.Match(text, @"^(?<dose>[nµumcd]?Gy)(?:\s*[·*.]\s*|\s+)?(?<length>mm|cm|dm|m)(?<power>\^?2|²)?$");
        if (product.Success)
            text = product.Groups["dose"].Value + "·" + product.Groups["length"].Value + (product.Groups["power"].Success ? "²" : "");
        text = new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray());
        var slash = text.IndexOf('/');
        text = slash < 0 ? TimeWord(text) : text[..slash] + "/" + TimeWord(text[(slash + 1)..]);
        if (text.Length > 1 && text[0] == 'u' && Find("µ" + text[1..]) is not null) text = "µ" + text[1..];
        if (text.EndsWith("Vp", StringComparison.OrdinalIgnoreCase)) text = text[..^1];
        return text;
    }

    /// <summary>True when the text (brackets allowed) is a unit this class knows.</summary>
    public static bool IsKnown(string? unit) => Find(Normalize(unit)) is not null;

    /// <summary>
    /// True when header text in brackets reads as a unit: a known unit, or one short word with no spaces or digits
    /// ("counts"). "(tube 1)" is not a unit.
    /// </summary>
    public static bool LooksLikeUnit(string? text) =>
        !string.IsNullOrWhiteSpace(text) && (IsKnown(text) || (text.Trim().Length <= 12 && !text.Trim().Any(c => char.IsWhiteSpace(c) || char.IsDigit(c))));

    /// <summary>
    /// Compares the unit a file gives a value with the unit of the field it goes into. Only one side with a unit fills
    /// as before; the same unit fills; the same quantity converts; anything else (a different quantity, another unit
    /// system, a unit not recognised on either side) is refused.
    /// </summary>
    public static UnitCheck Compare(string? fileUnit, string? fieldUnit)
    {
        if (string.IsNullOrWhiteSpace(fileUnit) || string.IsNullOrWhiteSpace(fieldUnit)) return new(UnitFit.Fill);
        var file = Normalize(fileUnit);
        var field = Normalize(fieldUnit);
        if (string.Equals(file, field, StringComparison.Ordinal)) return new(UnitFit.Fill);
        if (Find(file) is not { } from || Find(field) is not { } to) return new(UnitFit.Refuse, 0, NotRecognised);
        if (from.Quantity != to.Quantity)
            return new(UnitFit.Refuse, 0, SiForm(from.Quantity) == SiForm(to.Quantity) ? OtherSystem : null);
        var shift = from.Exponent - to.Exponent;
        return shift == 0 ? new(UnitFit.Fill) : new(UnitFit.Convert, shift);
    }

    // rem and rad are the older units of Sv and Gy: same kind of quantity, but no conversion here.
    private static string SiForm(string quantity) => quantity.Replace("rem", "Sv").Replace("rad", "Gy");

    /// <summary>
    /// The value times 10^shift, worked out in decimal from the value's shortest round-trip text, so only the decimal
    /// point moves. False when the value does not fit a decimal.
    /// </summary>
    public static bool TryShift(double value, int shift, out decimal result)
    {
        result = 0;
        if (!double.IsFinite(value) ||
            !decimal.TryParse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return false;
        try
        {
            var power = 1m;
            for (var i = 0; i < Math.Abs(shift); i++) power *= 10m;
            result = shift >= 0 ? number * power : number / power;
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    /// <summary>A converted value as text, without trailing zeros or an exponent (2010, 0.002).</summary>
    public static string Format(decimal value, IFormatProvider provider) => value.ToString("0.############################", provider);

    /// <summary>Why a value was not filled: "file mrem, field mSv, different unit system, not filled".</summary>
    public static string Reason(UnitCheck check, string fileUnit, string fieldUnit) =>
        $"file {fileUnit.Trim()}, field {fieldUnit.Trim()}, {(check.Reason is { } reason ? reason + ", " : "")}not filled";

    /// <summary>The line listed for a value that was not filled because of its unit: "Dose: file mGy/s, field mGy/min, not filled".</summary>
    public static string Refusal(string field, UnitCheck check, string fileUnit, string fieldUnit) =>
        $"{field}: {Reason(check, fileUnit, fieldUnit)}";

    /// <summary>
    /// The quantity and power of ten of a unit this class knows (mGy: "Gy", -3), after <see cref="Normalize"/>; false when the
    /// unit is not known. The reading entry (Q7) uses it to convert a typed unit.
    /// </summary>
    public static bool TryDescribe(string? unit, out string quantity, out int exponent)
    {
        quantity = "";
        exponent = 0;
        if (Find(Normalize(unit)) is not { } known) return false;
        quantity = known.Quantity;
        exponent = known.Exponent;
        return true;
    }

    private static Known? Find(string unit)
    {
        if (unit.Length == 0) return null;
        if (KnownUnits.TryGetValue(unit, out var known)) return known;
        // Capitals or lower case in the base ("GY", "mgy", "S") are accepted when only one known unit matches; the
        // prefix letter must match exactly, so "MGy", "MSv", "MR" and "MS" are not read as milli.
        var matches = KnownUnits.Where(p => p.Key.Length == unit.Length &&
                                            string.CompareOrdinal(p.Key, 0, unit, 0, p.Value.PrefixLength) == 0 &&
                                            string.Compare(p.Key, p.Value.PrefixLength, unit, p.Value.PrefixLength, unit.Length, StringComparison.OrdinalIgnoreCase) == 0)
            .Take(2).ToList();
        return matches.Count == 1 ? matches[0].Value : null;
    }
}
