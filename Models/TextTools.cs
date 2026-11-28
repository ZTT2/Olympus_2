using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models;

/// <summary>
/// The small text helpers every manager and view model used to copy privately (WP-63). Each does exactly what the copies did,
/// so a site that moved here stores and shows the same text. A copy that did <b>not</b> trim, and the five
/// <c>string.IsNullOrEmpty</c> sites that keep whitespace-only text, are not these helpers: they stay where they are, because
/// stored text would change.
/// </summary>
internal static class TextTools
{
    /// <summary>The typed text trimmed; null when it is null, empty or only white space (the stored form of "not given").</summary>
    public static string? NullIfBlank(this string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>The typed text trimmed, or <paramref name="fallback"/> when it is null, empty or only white space. The fallback is a constant: it is evaluated before the call.</summary>
    public static string TextOr(this string? text, string fallback) => string.IsNullOrWhiteSpace(text) ? fallback : text.Trim();

    /// <summary>"1 unit", "4 units": the count and the word, <paramref name="many"/> when the plural is not the word with an "s".</summary>
    public static string Plural(this int count, string one, string? many = null) => $"{count} {count.PluralWord(one, many)}";

    /// <inheritdoc cref="Plural(int, string, string?)"/>
    public static string Plural(this long count, string one, string? many = null) => $"{count} {count.PluralWord(one, many)}";

    /// <summary>The bare word for a count: "unit" for 1, "units" otherwise (<paramref name="many"/> when the plural is not the word with an "s").</summary>
    public static string PluralWord(this int count, string one, string? many = null) => count == 1 ? one : many ?? one + "s";

    /// <inheritdoc cref="PluralWord(int, string, string?)"/>
    public static string PluralWord(this long count, string one, string? many = null) => count == 1 ? one : many ?? one + "s";

    /// <summary>Text for comparing names: trimmed, every run of white space one space, lower case (invariant); null is "".</summary>
    public static string Norm(this string? text) => Regex.Replace((text ?? string.Empty).Trim(), @"\s+", " ").ToLowerInvariant();

    /// <summary>Whether <paramref name="value"/> holds <paramref name="text"/>; false for null. The comparison stays the caller's choice (most filters are ordinal, a few follow the culture).</summary>
    public static bool ContainsText(this string? value, string text, StringComparison comparison = StringComparison.OrdinalIgnoreCase) =>
        value?.Contains(text, comparison) == true;

    /// <summary>
    /// "<paramref name="prefix"/> n" for the first n from <paramref name="start"/> up that no name in <paramref name="existing"/> already has
    /// (names compare ignoring case). With nothing taken it is "<paramref name="prefix"/> <paramref name="start"/>", so a numbering by count
    /// stays as it was until a deletion would have made two items share a name.
    /// </summary>
    public static string NextNumbered(string prefix, System.Collections.Generic.IEnumerable<string?> existing, int start)
    {
        var taken = new System.Collections.Generic.HashSet<string>(existing.Where(n => n is not null).Select(n => n!.Trim()), StringComparer.OrdinalIgnoreCase);
        var n = Math.Max(1, start);
        while (taken.Contains(prefix + " " + n.ToString(System.Globalization.CultureInfo.InvariantCulture))) n++;
        return prefix + " " + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
