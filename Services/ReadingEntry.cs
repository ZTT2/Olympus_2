using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Olympus_2.Services;

/// <summary>What the reading entry did with typed text.</summary>
public enum ReadingEntryKind
{
    /// <summary>Nothing to do: a plain number, or text this class does not read. The box keeps what was typed.</summary>
    Unchanged,
    /// <summary>A sum or a value with a unit: <see cref="ReadingEntryResult.Text"/> is the number for the field.</summary>
    Replaced,
    /// <summary>Not accepted, with a polite <see cref="ReadingEntryResult.Problem"/>; the box keeps what was typed.</summary>
    Refused
}

/// <summary>
/// A value that looks like it was typed in another unit than the last one of the same reading: about 8.76, 1000, 2.54 or 10
/// times (or one over that) the earlier value. It only asks; it never changes a value by itself.
/// </summary>
public sealed record WrongUnitSuspicion(double Factor, bool TooBig, double Suggested, string Hint)
{
    public string Message(string? previousText) =>
        (TooBig
            ? $"That is about {Factor.ToString("0.##", CultureInfo.CurrentCulture)} times the last value"
            : $"That is about 1/{Factor.ToString("0.##", CultureInfo.CurrentCulture)} of the last value") +
        (string.IsNullOrWhiteSpace(previousText) ? "" : $" ({previousText})") + $" ({Hint}). Wrong unit?";
}

/// <summary>The outcome of <see cref="ReadingEntry.Read"/>.</summary>
public sealed record ReadingEntryResult(ReadingEntryKind Kind, string Typed, string? Text = null, double? Value = null,
    string? Explanation = null, string? Problem = null, WrongUnitSuspicion? Suspicion = null)
{
    public static ReadingEntryResult Unchanged(string typed, WrongUnitSuspicion? suspicion = null) =>
        new(ReadingEntryKind.Unchanged, typed, Suspicion: suspicion);
}

/// <summary>
/// The one reading-entry parser (Q1 and Q7): typed text in, a value in the field's unit and a short explanation out. A sum
/// (<c>=12.4*1.013</c>, or <c>(12.4+12.6+12.5)/3</c> when it cannot be a plain number) is worked out by
/// <see cref="ReadingExpression"/>; a value with a unit (<c>850 mR</c>, <c>300 µGy</c>, <c>14 in</c>, <c>2 R/min</c>) is converted
/// into the field's unit with <see cref="MeasurementUnits"/> (prefixes by powers of ten, in decimal) plus two
/// factors: air kerma (1 R = 8.76 mGy) and inches (25.4 mm). Units convert only between the same quantity; anything else is
/// refused politely. Plain numbers are never touched (negative numbers, 1e-3, dates and ranges stay as typed). The stored value
/// stays an ordinary number: nothing about the typed text is stored. Pure: no UI.
/// </summary>
public static partial class ReadingEntry
{
    /// <summary>1 R of exposure is 8.76 mGy of air kerma.</summary>
    public const decimal GrayPerRoentgen = 0.00876m;

    private const decimal MillimetresPerInch = 25.4m;

    private static readonly Dictionary<string, decimal> Lengths = new(StringComparer.Ordinal)
    {
        ["mm"] = 1m, ["cm"] = 10m, ["m"] = 1000m, ["in"] = MillimetresPerInch, ["inch"] = MillimetresPerInch,
        ["inches"] = MillimetresPerInch, ["\""] = MillimetresPerInch, ["″"] = MillimetresPerInch,
    };

    // A number then a unit: "850 mR", "300µGy", "14 in", "2 R/min", "7\"" (the unit does not start with a digit, sign or bracket).
    [GeneratedRegex(@"^(?<n>[-+−]?(?:\d+(?:[.,]\d*)?|[.,]\d+)(?:[eE][-+]?\d+)?)\s*(?<u>[^\d\s=+\-*/^().,][^=]*)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberWithUnit();

    [GeneratedRegex(@"^\d{1,4}\s*[-/.]\s*\d{1,2}(\s*[-/.]\s*\d{1,4})?$", RegexOptions.CultureInvariant)]
    private static partial Regex DateLike();

    [GeneratedRegex(@"^\d+(?:[.,]\d+)?\s*[-–−]\s*\d+(?:[.,]\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex RangeLike();

    [GeneratedRegex(@"[\d)]\s*[-+*/^×÷−–]", RegexOptions.CultureInvariant)]
    private static partial Regex BinaryOperator();

    /// <summary>Reads a plain number as the app does: in the current culture or with a '.' decimal point.</summary>
    public static bool TryParseNumber(string? text, CultureInfo culture, out double value) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, culture, out value) ||
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// Reads what was typed into a reading box of a field in <paramref name="fieldUnit"/> (null or empty: no unit). When
    /// <paramref name="previous"/> (the last value of this reading) is given, a value 8.76, 1000, 2.54 or 10 times it, or one
    /// over that, adds a <see cref="WrongUnitSuspicion"/> (unless the user typed a unit, which says what they mean).
    /// </summary>
    public static ReadingEntryResult Read(string? typed, string? fieldUnit, double? previous = null, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var text = typed?.Trim() ?? "";
        if (text.Length == 0) return ReadingEntryResult.Unchanged(typed ?? "");

        // 1. A plain number stays as typed (-5, 1e-3, 12,4 in a comma culture): only the wrong-unit question applies.
        if (TryParseNumber(text, culture, out var plain))
            return ReadingEntryResult.Unchanged(text, Suspect(plain, previous));

        // 2. A sum: "=12.4*1.013", or one that cannot be anything else.
        if (text[0] == '=')
        {
            var body = text[1..].Trim();
            if (!ReadingExpression.TryEvaluate(body, culture, out var answer, out var error))
                return new(ReadingEntryKind.Refused, text, Problem: error);
            return Sum(text, answer, previous, culture);
        }

        if (LooksLikeSum(text) && ReadingExpression.TryEvaluate(text, culture, out var implicitAnswer, out _))
            return Sum(text, implicitAnswer, previous, culture);

        // 3. A value with a unit.
        var match = NumberWithUnit().Match(text);
        if (match.Success) return WithUnit(text, match.Groups["n"].Value, match.Groups["u"].Value.Trim(), fieldUnit, culture);

        return ReadingEntryResult.Unchanged(text);
    }

    /// <summary>
    /// True when text without a leading "=" is a sum: only sum characters, a binary operator, and not a date (3/1, 2026-11-05),
    /// a range (5-10) or a plain number.
    /// </summary>
    public static bool LooksLikeSum(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length < 3 || !ReadingExpression.HasOnlySumCharacters(trimmed)) return false;
        if (DateLike().IsMatch(trimmed) || RangeLike().IsMatch(trimmed)) return false;
        return BinaryOperator().IsMatch(trimmed);
    }

    private static ReadingEntryResult Sum(string typed, double answer, double? previous, CultureInfo culture)
    {
        var shown = FormatNumber(answer, 10, culture);
        return new(ReadingEntryKind.Replaced, typed, shown, answer, "= " + shown, Suspicion: Suspect(answer, previous));
    }

    private static ReadingEntryResult WithUnit(string typed, string numberText, string unit, string? fieldUnit, CultureInfo culture)
    {
        if (!TryParseNumber(numberText.Replace('−', '-'), culture, out var number)) return ReadingEntryResult.Unchanged(typed);
        var source = Describe(unit);
        // Not a unit we know: leave the text alone (the field then says "Not a number" as before).
        if (source is null) return ReadingEntryResult.Unchanged(typed);

        if (string.IsNullOrWhiteSpace(fieldUnit))
            return new(ReadingEntryKind.Refused, typed,
                Problem: $"This reading has no unit, so {unit} cannot be converted. Type the number only.");
        var target = Describe(fieldUnit);
        if (target is null)
            return new(ReadingEntryKind.Refused, typed, Problem: $"Olympus does not know the unit of this reading ({fieldUnit.Trim()}). Type the number only.");
        if (source.Quantity != target.Quantity)
            return new(ReadingEntryKind.Refused, typed,
                Problem: $"{unit} measures something else than {fieldUnit.Trim()}, so it cannot go in this field. Type the value in {fieldUnit.Trim()}.");

        if (!MeasurementUnits.TryShift(number, 0, out var exact))
            return new(ReadingEntryKind.Refused, typed, Problem: "That number is too large to convert.");
        decimal converted;
        try
        {
            converted = exact * source.Scale / target.Scale;
        }
        catch (OverflowException)
        {
            return new(ReadingEntryKind.Refused, typed, Problem: "That number is too large to convert.");
        }

        converted = RoundSignificant(converted, 7);
        var text = MeasurementUnits.Format(converted, culture);
        var value = (double)converted;
        var explanation = Normalised(unit) == Normalised(fieldUnit)
            ? $"{text} {fieldUnit.Trim()}"
            : $"{MeasurementUnits.Format(exact, culture)} {unit} → {text} {fieldUnit.Trim()}";
        // The user said which unit they mean, so no wrong-unit question here.
        return new(ReadingEntryKind.Replaced, typed, text, value, explanation);
    }

    private static string Normalised(string unit) => Describe(unit) is { } d ? d.Quantity + d.Scale.ToString(CultureInfo.InvariantCulture) : unit.Trim();

    private sealed record Dim(string Quantity, decimal Scale);

    // A unit as a quantity and the size of one unit in the quantity's base (Gy, Gy/s ..., mm).
    private static Dim? Describe(string unit)
    {
        var trimmed = unit.Trim();
        if (Lengths.TryGetValue(trimmed, out var mm)) return new("length", mm);
        if (Lengths.TryGetValue(trimmed.TrimEnd('.'), out var withDot)) return new("length", withDot);
        if (trimmed.Equals("in", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("inch", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("inches", StringComparison.OrdinalIgnoreCase)) return new("length", MillimetresPerInch);
        if (!MeasurementUnits.TryDescribe(trimmed, out var quantity, out var exponent)) return null;
        var scale = Pow10(exponent);
        // Exposure (R) and air kerma (Gy) are one quantity here: 1 R = 8.76 mGy. Sv, rem and rad keep their own quantity.
        if (quantity == "R" || quantity.StartsWith("R/", StringComparison.Ordinal))
        {
            quantity = "Gy" + quantity[1..];
            scale *= GrayPerRoentgen;
        }

        return new(quantity, scale);
    }

    private static decimal Pow10(int exponent)
    {
        var power = 1m;
        for (var i = 0; i < Math.Abs(exponent); i++) power *= 10m;
        return exponent >= 0 ? power : 1m / power;
    }

    private static decimal RoundSignificant(decimal value, int digits)
    {
        if (value == 0) return 0;
        var magnitude = (int)Math.Floor(Math.Log10((double)Math.Abs(value))) + 1;
        return Math.Round(value, Math.Clamp(digits - magnitude, 0, 20), MidpointRounding.AwayFromZero);
    }

    private static string FormatNumber(double value, int digits, CultureInfo culture)
    {
        var text = value.ToString("G" + digits, CultureInfo.InvariantCulture);
        if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && (d != 0 || value == 0))
            return MeasurementUnits.Format(d, culture);
        return value.ToString("G" + digits, culture);
    }

    private static readonly (double Factor, string Hint)[] Factors =
    [
        (1000, "mGy against µGy, or m against mm"),
        (8.76, "R against mGy"),
        (2.54, "inches against cm"),
        (10, "mm against cm"),
    ];

    /// <summary>
    /// The wrong-unit question: whether <paramref name="value"/> is about 8.76, 1000, 2.54 or 10 times <paramref name="previous"/>,
    /// or one over that (within 5 %). Null when it is not, or when there is no earlier value to compare with.
    /// </summary>
    public static WrongUnitSuspicion? Suspect(double value, double? previous)
    {
        if (previous is not { } last || !double.IsFinite(value) || !double.IsFinite(last) || last == 0 || value == 0) return null;
        if (Math.Sign(value) != Math.Sign(last)) return null;
        var ratio = value / last;
        foreach (var (factor, hint) in Factors)
        {
            if (Math.Abs(ratio / factor - 1) <= 0.05) return new(factor, true, value / factor, hint);
            if (Math.Abs(ratio * factor - 1) <= 0.05) return new(factor, false, value * factor, hint);
        }

        return null;
    }

    /// <summary>A suggested value as the box takes it (shortest text with up to 7 significant digits).</summary>
    public static string FormatSuggested(double value, CultureInfo? culture = null) => FormatNumber(value, 7, culture ?? CultureInfo.CurrentCulture);
}
