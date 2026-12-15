using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing.PastResults;

/// <summary>How a date such as 03/04/2021 is read.</summary>
public enum PastDateOrder
{
    MonthFirst,
    DayFirst
}

/// <summary>A date read from a source: the day, or that its order must be chosen, or why it is refused.</summary>
public readonly record struct PastDate(DateTime? Day, bool NeedsOrder, string? Problem);

/// <summary>A number read from a source: its value, the decimals it was written with and the text behind it (its unit).</summary>
public readonly record struct PastNumber(double Value, int Decimals, string? Tail);

/// <summary>
/// Reads the dates, numbers, units and result words of past results exactly as the source gives them (Q37, Q38). Nothing is guessed:
/// a date that can be two days needs a choice, and a number that can be two numbers is refused. Pure.
/// </summary>
public static partial class PastResultText
{
    private static readonly string[] NamedMonthFormats =
    {
        "d MMM yyyy", "d MMMM yyyy", "d-MMM-yyyy", "d-MMMM-yyyy", "d/MMM/yyyy", "MMM d yyyy", "MMMM d yyyy", "MMM d, yyyy", "MMMM d, yyyy", "yyyy MMM d",
        "d MMM yy", "d-MMM-yy", "ddd d MMM yyyy", "dddd d MMMM yyyy", "dddd, MMMM d, yyyy", "dddd, d MMMM yyyy"
    };

    [GeneratedRegex(@"^(\d{4})[-/.](\d{1,2})[-/.](\d{1,2})$", RegexOptions.CultureInvariant)]
    private static partial Regex YearFirst();

    [GeneratedRegex(@"^(\d{1,2})[-/. ](\d{1,2})[-/. ](\d{4}|\d{2})$", RegexOptions.CultureInvariant)]
    private static partial Regex Numeric();

    [GeneratedRegex(@"[T ]+\d{1,2}:\d{2}(:\d{2}(\.\d+)?)?\s*([AaPp]\.?[Mm]\.?)?(Z|[+-]\d{2}:?\d{2})?$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex TimeOfDay();

    [GeneratedRegex(@"^([+\-−]?)(\d[\d.,]*)(?:[eE]([+\-]?\d{1,3}))?(?:\s*(\D.*))?$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberAndTail();

    /// <summary>
    /// Reads a date: a year first, a month by name, or two numbers and a year in <paramref name="order"/> (null: not chosen). A date in
    /// the future or before 1950 is refused.
    /// </summary>
    public static PastDate Date(string? text, PastDateOrder? order, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(text)) return new PastDate(null, false, "No date.");
        var clean = TimeOfDay().Replace(text.Trim(), string.Empty).Trim();
        DateTime? day = null;
        if (YearFirst().Match(clean) is { Success: true } y) day = Day(Int(y, 1), Int(y, 2), Int(y, 3));
        else if (Numeric().Match(clean) is { Success: true } n)
        {
            int a = Int(n, 1), b = Int(n, 2), year = Year(n.Groups[3].Value, today);
            var monthFirst = Day(year, a, b);
            var dayFirst = Day(year, b, a);
            if (monthFirst is not null && dayFirst is not null && monthFirst != dayFirst && order is null) return new PastDate(null, true, null);
            day = order switch
            {
                PastDateOrder.MonthFirst => monthFirst,
                PastDateOrder.DayFirst => dayFirst,
                _ => monthFirst ?? dayFirst
            };
            if (day is null && (monthFirst ?? dayFirst) is not null)
                return new PastDate(null, false, $"\"{text.Trim()}\" is not a date in the chosen order ({(order == PastDateOrder.MonthFirst ? "month first" : "day first")}).");
        }
        else if (DateTime.TryParseExact(clean.Replace(".", string.Empty, StringComparison.Ordinal), NamedMonthFormats, CultureInfo.InvariantCulture,
                     DateTimeStyles.AllowWhiteSpaces, out var named)) day = named.Date;

        if (day is not { } d) return new PastDate(null, false, $"\"{text.Trim()}\" is not a date Olympus can read.");
        if (d > today.Date) return new PastDate(null, false, $"The date {d.ToIsoDay()} is in the future.");
        return d.Year < 1950 ? new PastDate(null, false, $"The date {d.ToIsoDay()} is before 1950.") : new PastDate(d, false, null);
    }

    private static int Int(Match m, int group) => int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);

    /// <summary>A two-digit year is this century's, or the last one's when that would be in the future.</summary>
    private static int Year(string text, DateTime today)
    {
        var year = int.Parse(text, CultureInfo.InvariantCulture);
        return text.Length == 4 ? year : 2000 + year <= today.Year ? 2000 + year : 1900 + year;
    }

    private static DateTime? Day(int year, int month, int day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) ? new DateTime(year, month, day) : null;

    /// <summary>
    /// The order the dates themselves prove (one has a day above 12), or null when none does or they prove both. The person sees it and
    /// can change it.
    /// </summary>
    public static PastDateOrder? ProvenOrder(IEnumerable<string?> dates)
    {
        bool monthFirst = false, dayFirst = false;
        foreach (var text in dates)
        {
            if (string.IsNullOrWhiteSpace(text) || Numeric().Match(TimeOfDay().Replace(text.Trim(), string.Empty).Trim()) is not { Success: true } m) continue;
            if (Int(m, 1) > 12) dayFirst = true;
            if (Int(m, 2) > 12) monthFirst = true;
        }

        return monthFirst == dayFirst ? null : monthFirst ? PastDateOrder.MonthFirst : PastDateOrder.DayFirst;
    }

    /// <summary>True when a date of the source can be read in two ways.</summary>
    public static bool HasAmbiguousDate(IEnumerable<string?> dates, DateTime today) => dates.Any(d => Date(d, null, today).NeedsOrder);

    /// <summary>
    /// Reads a number and the text behind it ("81.2 kVp"). Null with <paramref name="problem"/> when the text is not a number or can be
    /// read as two numbers ("1,234").
    /// </summary>
    public static PastNumber? Number(string text, out string? problem)
    {
        problem = null;
        var given = text.Trim();
        if (NumberAndTail().Match(given) is not { Success: true } m)
        {
            problem = $"\"{given}\" is not a number.";
            return null;
        }

        var digits = m.Groups[2].Value.TrimEnd('.', ',');
        if (Plain(digits) is not { } plain)
        {
            problem = $"\"{given}\" can be read as two different numbers. Write it without the comma.";
            return null;
        }

        var exponent = m.Groups[3].Success ? "e" + m.Groups[3].Value : string.Empty;
        if (!double.TryParse(plain + exponent, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
        {
            problem = $"\"{given}\" is not a number.";
            return null;
        }

        var point = plain.IndexOf('.', StringComparison.Ordinal);
        var decimals = point < 0 ? 0 : plain.Length - point - 1;
        if (exponent.Length > 0) decimals = Math.Max(0, decimals - int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture));
        return new PastNumber(m.Groups[1].Value is "-" or "−" ? -value : value, Math.Min(decimals, 8), m.Groups[4].Success ? m.Groups[4].Value.Trim().NullIfBlank() : null);
    }

    /// <summary>The digits with a point as the decimal sign and no thousands signs; null when that can't be told.</summary>
    private static string? Plain(string s)
    {
        int commas = s.Count(c => c == ','), points = s.Count(c => c == '.');
        if (commas == 0 && points <= 1) return s;
        if (commas > 0 && points > 0)
        {
            var last = Math.Max(s.LastIndexOf(','), s.LastIndexOf('.'));
            var mark = s[last];
            if (s.Count(c => c == mark) > 1) return null;
            var whole = s[..last];
            return Grouped(whole, mark == ',' ? '.' : ',') ? whole.Replace(",", "", StringComparison.Ordinal).Replace(".", "", StringComparison.Ordinal) + "." + s[(last + 1)..] : null;
        }

        var sign = commas > 0 ? ',' : '.';
        if (commas + points > 1) return Grouped(s, sign) ? s.Replace(sign.ToString(), "", StringComparison.Ordinal) : null;
        var at = s.IndexOf(',', StringComparison.Ordinal);
        // "1,234" is 1234 or 1.234; "0,234" and "81,2" can only be a decimal comma.
        return s.Length - at - 1 == 3 && s[..at] != "0" ? null : s.Replace(',', '.');
    }

    private static bool Grouped(string s, char sign)
    {
        var parts = s.Split(sign);
        return parts[0].Length is >= 1 and <= 3 && parts.Skip(1).All(p => p.Length == 3) && parts.All(p => p.All(char.IsDigit));
    }

    /// <summary>A unit as it is compared: no spaces, one kind of µ, "%" for "percent".</summary>
    public static string UnitKey(string? unit)
    {
        var key = new string((unit ?? string.Empty).Where(c => !char.IsWhiteSpace(c)).Select(c => c == 'μ' ? 'µ' : c).ToArray()).Trim('(', ')', '[', ']');
        return key.Equals("percent", StringComparison.OrdinalIgnoreCase) || key.Equals("pct", StringComparison.OrdinalIgnoreCase) ? "%" : key;
    }

    /// <summary>The same unit, in other capitals too ("KVP") but never with another prefix (mGy is not MGy).</summary>
    public static bool SameUnit(string? a, string? b)
    {
        string x = UnitKey(a), y = UnitKey(b);
        if (!string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) return false;
        return x.Length == 0 || x[0] == y[0] || char.ToLowerInvariant(x[0]) is not ('m' or 'p');
    }

    private static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
    {
        ["pass"] = TestStatus.Pass, ["passed"] = TestStatus.Pass, ["passes"] = TestStatus.Pass, ["p"] = TestStatus.Pass, ["ok"] = TestStatus.Pass,
        ["satisfactory"] = TestStatus.Pass, ["acceptable"] = TestStatus.Pass, ["compliant"] = TestStatus.Pass,
        ["fail"] = TestStatus.Fail, ["failed"] = TestStatus.Fail, ["fails"] = TestStatus.Fail, ["f"] = TestStatus.Fail, ["unsatisfactory"] = TestStatus.Fail,
        ["unacceptable"] = TestStatus.Fail, ["notacceptable"] = TestStatus.Fail, ["noncompliant"] = TestStatus.Fail, ["notcompliant"] = TestStatus.Fail,
        ["recorded"] = TestStatus.Recorded, ["informational"] = TestStatus.Recorded, ["info"] = TestStatus.Recorded,
        ["notperformed"] = TestStatus.NotPerformed, ["nottested"] = TestStatus.NotPerformed, ["notdone"] = TestStatus.NotPerformed, ["na"] = TestStatus.NotPerformed,
        ["notapplicable"] = TestStatus.NotPerformed
    };

    /// <summary>The result a word says (Pass, Fail, Recorded, Not performed), or null when Olympus does not know the word.</summary>
    public static string? StatusOf(string? word) => Words.GetValueOrDefault(Import.CsvMapping.Key(word ?? string.Empty));

    /// <summary>Every word <see cref="StatusOf"/> knows, as compared.</summary>
    public static IReadOnlyCollection<string> KnownWords => Words.Keys;
}
