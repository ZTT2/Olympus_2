using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models;

/// <summary>
/// A number read from what the user typed: the value, whether a single "," or "." could have been a thousands
/// separator ("1,000", "12.500"), and the value as invariant text built from the typed digits (so "7,50" is "7.50").
/// </summary>
public readonly record struct TypedNumber(double? Value, bool Ambiguous, string? Invariant)
{
    public bool IsValid => Value is not null;
}

/// <summary>
/// The two ways text becomes a number (WP-07). <see cref="ParseTyped"/> reads what the user is
/// typing, in either decimal mark; <see cref="ParseStored"/> reads text already stored: today's reader (current culture,
/// then invariant) plus one rule for a decimal comma that reads as nothing today. File formats (DICOM, JSON, the formula
/// lexer, report layouts) use neither: they are invariant.
/// </summary>
public static partial class NumberText
{
    /// <summary>
    /// Reads typed text in either decimal mark. One "," or "." followed by exactly three digits (and a non-zero whole
    /// part) is ambiguous: it is read as the culture's decimal mark when it is one, otherwise as a thousands separator,
    /// and <see cref="TypedNumber.Ambiguous"/> is set. Several separators are read as thousands groups; both kinds
    /// together are read with the last one as the decimal mark. Null value when the text is not a number.
    /// </summary>
    public static TypedNumber ParseTyped(string? text, CultureInfo culture)
    {
        var match = TypedPattern().Match(text?.Trim() ?? "");
        if (!match.Success) return default;
        var m = match.Groups["mantissa"].Value; var ambiguous = false;
        var commas = m.Count(c => c == ','); var points = m.Count(c => c == '.');
        if (commas > 0 && points > 0)
        {
            var last = System.Math.Max(m.LastIndexOf(','), m.LastIndexOf('.')); var dec = m[last]; var group = dec == ',' ? '.' : ',';
            var whole = m[..last]; var fraction = m[(last + 1)..];
            if (whole.Contains(dec) || fraction.Any(c => !char.IsAsciiDigit(c)) || !Grouped(whole, group)) return default;
            m = whole.Replace(group.ToString(), "") + "." + fraction;
        }
        else if (commas + points > 0)
        {
            var sep = commas > 0 ? ',' : '.'; var pieces = m.Split(sep);
            if (pieces.Length > 2)
            {
                if (!Grouped(m, sep)) return default;
                m = string.Concat(pieces);
            }
            else
            {
                var zeros = pieces[0].Length == 0 || pieces[0].All(c => c == '0');
                ambiguous = pieces[1].Length == 3 && !zeros;
                var decimalSeparator = !ambiguous || culture.NumberFormat.NumberDecimalSeparator == sep.ToString();
                m = decimalSeparator ? (pieces[0].Length == 0 ? "0" : pieces[0]) + "." + pieces[1] : string.Concat(pieces);
            }
        }
        var number = match.Groups["sign"].Value + m + match.Groups["exp"].Value;
        return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? new TypedNumber(value, ambiguous, number) : default;
    }

    /// <summary>
    /// Reads stored text: today's reader exactly (current culture, then invariant, <see cref="NumberStyles.Float"/>), and
    /// only when that gives no value, a decimal comma ("7,5", "-0,5", "0,12"; optional sign, digits, one ",", digits).
    /// "1,000", "12,500" and "125,000" (one to three digits, ",", exactly three digits) could be a thousands form and stay
    /// no value. So nothing that reads today reads differently.
    /// </summary>
    public static bool TryParseStored(string? text, out double value)
    {
        var t = text?.Trim();
        if (TryParseToday(t, out value)) return true;
        if (t is not null && DecimalComma().Match(t) is { Success: true } m && !(m.Groups["after"].Length == 3 && m.Groups["before"].Length <= 3))
            return double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        value = 0;
        return false;
    }

    /// <inheritdoc cref="TryParseStored(string?, out double)"/>
    public static double? ParseStored(string? text) => TryParseStored(text, out var value) ? value : null;

    /// <summary>
    /// The text to store for a typed number. Text with no "," that reads with a point is kept as typed; otherwise the
    /// typed digits with a point ("7,5" is "7.5"). Kept as typed: text that is not a number (validation reports it), and
    /// an ambiguous "1,000" or "1.000" read as a thousands separator in <paramref name="culture"/> (it reads as it does
    /// today).
    /// </summary>
    public static string NormaliseTyped(string text, CultureInfo culture)
    {
        var t = text.Trim();
        if (!t.Contains(',') && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) return t;
        var typed = ParseTyped(t, culture);
        if (typed.Invariant is not { } invariant) return t;
        if (typed.Ambiguous && culture.NumberFormat.NumberDecimalSeparator != (t.Contains(',') ? "," : ".")) return t;
        return invariant;
    }

    /// <summary>
    /// Stored number text as shown on this computer: a plain number written with a point gets the culture's decimal
    /// mark ("7.5" is "7,5" in German). Done on the text, never through a double; anything else is shown as stored.
    /// </summary>
    public static string ForDisplay(string stored, CultureInfo culture)
    {
        var mark = culture.NumberFormat.NumberDecimalSeparator;
        if (mark == "." || stored.Contains(',') || !double.TryParse(stored.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            return stored;
        return stored.Replace(".", mark);
    }

    /// <summary>Items of a typed number list: ";" and new lines separate, and "," too unless it is the culture's decimal mark.</summary>
    public static string[] SplitTypedList(string? text, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(text)) return System.Array.Empty<string>();
        var separators = culture.NumberFormat.NumberDecimalSeparator == "," ? new[] { ';', '\n', '\r' } : new[] { ';', '\n', '\r', ',' };
        return text.Split(separators, System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries);
    }

    /// <summary>
    /// A stored number list that is exactly one "," between digits, with no ".", ";" or space ("7,5"): it may be one
    /// number or two. It keeps today's reading (two items), is never rewritten by opening and saving, and is listed by
    /// the WP-07 scan.
    /// </summary>
    public static bool IsAmbiguousList(string? stored) => stored is not null && DecimalComma().IsMatch(stored.Trim());

    /// <summary>
    /// A stored number list that may hold a decimal comma: no ";", and a piece between "/" or ", " is of the "7,5" form
    /// (<see cref="IsAmbiguousList"/>): "7,5", "70 / 80 / 7,5", "0,6 / 1,2", "70, 7,5". The one rule for both the upgrade
    /// of an older model (which leaves it) and the editor (one chip to check, written back unchanged).
    /// </summary>
    public static bool IsAmbiguousStoredList(string? stored) => stored is not null && !stored.Contains(';') &&
        ListPiece().Split(stored).Any(IsAmbiguousList);

    /// <summary>
    /// Stored Number text that reads differently in formulas: it holds a "," and does not read with a point, so the
    /// test-suite reader (invariant) gives it no value. The editor marks it to check.
    /// </summary>
    public static bool NeedsCheck(string? stored) => stored is not null && stored.Contains(',') &&
        !double.TryParse(stored.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    /// <summary>The reader before WP-07, kept for validating reference values (current culture, then invariant).</summary>
    public static bool TryParseToday(string? text, out double value) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// A stored focal-spot text ("0,6 / 1,2") that the upgrade to small and large spots would misread: a piece between
    /// "/" or ";" holding a "," between digits and no ".". The upgrade leaves such text as it is.
    /// </summary>
    public static bool IsAmbiguousFocalSpots(string? stored) => stored is not null &&
        stored.Split(new[] { '/', ';' }, System.StringSplitOptions.TrimEntries).Any(p => !p.Contains('.') && DigitCommaDigit().IsMatch(p));

    private static bool Grouped(string text, char separator)
    {
        var groups = text.Split(separator);
        return groups[0].Length > 0 && groups.All(g => g.All(char.IsAsciiDigit)) && groups.Skip(1).All(g => g.Length == 3);
    }

    [GeneratedRegex(@"^(?<sign>[+-]?)(?<mantissa>(?:[0-9]+(?:[.,][0-9]+)*|[.,][0-9]+))(?<exp>[eE][+-]?[0-9]+)?$")]
    private static partial Regex TypedPattern();

    [GeneratedRegex(@"^[+-]?(?<before>[0-9]+),(?<after>[0-9]+)$")]
    private static partial Regex DecimalComma();

    [GeneratedRegex(@"/|,\s+")]
    private static partial Regex ListPiece();

    [GeneratedRegex(@"[0-9],[0-9]")]
    private static partial Regex DigitCommaDigit();
}
