using System.Text.RegularExpressions;

namespace Olympus.Sync.Contracts;

/// <summary>Olympus keeps no payment card number: the app and the sync service refuse a text with one (Q93).</summary>
public static partial class CardNumbers
{
    public const string Refusal = "This looks like a card number. Type something else: Olympus keeps no card numbers.";

    /// <summary>
    /// True when the text holds digits with the length, the first digits and the check digit of a payment card, with or without spaces and hyphens.
    /// The digits after the two letters of an international bank account number are not one: a practice may print its own in the payment text.
    /// </summary>
    public static bool IsIn(string? text) => text is not null && Candidate().Matches(text).Any(m => IsCard(new string(m.Value.Where(char.IsAsciiDigit).ToArray())));

    private static bool IsCard(string digits)
    {
        var two = int.Parse(digits[..2], System.Globalization.CultureInfo.InvariantCulture);
        var known = digits[0] switch
        {
            '4' => digits.Length is 13 or 16 or 19,
            '5' => two is >= 51 and <= 55 && digits.Length == 16,
            '2' => two is >= 22 and <= 27 && digits.Length == 16,
            '6' => digits.Length >= 16,
            '3' => two is 34 or 37 ? digits.Length == 15 : two is 30 or 36 or 38 or 39 ? digits.Length is 14 or 16 : two == 35 && digits.Length >= 16,
            _ => false
        };
        if (!known) return false;
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var d = digits[^(i + 1)] - '0';
            if (i % 2 == 1) d = d * 2 > 9 ? d * 2 - 9 : d * 2;
            sum += d;
        }

        return sum % 10 == 0;
    }

    [GeneratedRegex(@"(?<![0-9][ -]?)(?<!\b[A-Z]{2})[0-9](?:[ -]?[0-9]){12,18}(?![ -]?[0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex Candidate();
}
