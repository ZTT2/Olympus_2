using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The arithmetic of money (QoL D3), the same for the app and the sync service. Amounts are <see cref="decimal"/>, stored as invariant text, never
/// <see cref="double"/>. A line is rounded to the currency's smallest unit (half away from zero), its tax too, and a total is the sum of the
/// rounded lines.
/// </summary>
public static partial class MoneyMath
{
    private static readonly FrozenDictionary<string, int> Digits = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["BIF"] = 0, ["CLP"] = 0, ["DJF"] = 0, ["GNF"] = 0, ["ISK"] = 0, ["JPY"] = 0, ["KMF"] = 0, ["KRW"] = 0, ["PYG"] = 0, ["RWF"] = 0, ["UGX"] = 0,
        ["VND"] = 0, ["VUV"] = 0, ["XAF"] = 0, ["XOF"] = 0, ["XPF"] = 0,
        ["BHD"] = 3, ["IQD"] = 3, ["JOD"] = 3, ["KWD"] = 3, ["LYD"] = 3, ["OMR"] = 3, ["TND"] = 3
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>How many digits after the point the currency's smallest unit has (2 for most, 0 for yen, 3 for dinars).</summary>
    public static int DigitsOf(string? currency) => currency is not null && Digits.TryGetValue(currency, out var digits) ? digits : 2;

    /// <summary>Three capital letters, as ISO 4217 names currencies.</summary>
    public static bool IsCurrency(string? code) => code is { Length: 3 } && code.All(char.IsAsciiLetterUpper);

    public static decimal Round(decimal amount, string? currency) => Math.Round(amount, DigitsOf(currency), MidpointRounding.AwayFromZero);

    /// <summary>A line's amount and its tax, each rounded.</summary>
    public static (decimal Amount, decimal Tax) Line(decimal quantity, decimal unitPrice, bool noTax, decimal taxRate, string? currency)
    {
        var amount = Round(quantity * unitPrice, currency);
        return (amount, noTax ? 0m : Round(amount * taxRate / 100m, currency));
    }

    /// <summary>A stored number: digits with a point, at most 9 before and 4 after it. Null for anything else.</summary>
    public static decimal? Parse(string? stored) =>
        stored is not null && Stored().IsMatch(stored) && decimal.TryParse(stored, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value : null;

    /// <summary>The text a number is stored and sent as ("1250.5").</summary>
    public static string Store(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    public static string? Store(decimal? value) => value is { } v ? Store(v) : null;

    public static bool IsDay(string? text) => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    [GeneratedRegex(@"^-?\d{1,9}(\.\d{1,4})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Stored();
}
