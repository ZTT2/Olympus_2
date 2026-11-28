using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
namespace Olympus_2.Models.Testing.Suites;
/// <summary>The one rule for a free test id (finding A08-01): used by the library copy, the outline's copy and the new-test pattern.</summary>
public static class SuiteIds
{
    /// <summary>The longest test id the suite validator accepts.</summary>
    public const int MaxTestIdLength = 40;

    /// <summary>
    /// A free id for a test made from <paramref name="baseId"/> in <paramref name="definition"/>: letters and digits only, starting with a
    /// lower-case letter, not the id or a previous id of any test there (ignoring case), digits (2, 3, ...) appended until free, at most 40 characters.
    /// </summary>
    public static string FreeTestId(string? baseId, SuiteDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return FreeTestId(baseId, definition.Tests.SelectMany(t => (t.PreviousIds ?? new List<string>()).Prepend(t.Id)));
    }

    /// <summary>
    /// A new numeric test as every "Add test" path builds it (WP-34d, A22-25): id "test" + n for the lowest n that <paramref name="isTaken"/> does not
    /// refuse, name "New test n", the given section ("General" when null). Where it is inserted is up to the caller.
    /// </summary>
    public static SuiteTest NewNumberedTest(Func<string, bool> isTaken, string? section)
    {
        ArgumentNullException.ThrowIfNull(isTaken);
        var n = 1;
        while (isTaken("test" + n)) n++;
        return new SuiteTest { Id = "test" + n, Name = "New test " + n, Section = section ?? "General" };
    }

    /// <summary>The same rule against a plain list of taken ids (current and previous ids of the other tests).</summary>
    public static string FreeTestId(string? baseId, IEnumerable<string?> taken)
    {
        ArgumentNullException.ThrowIfNull(taken);
        var used = taken.Where(i => !string.IsNullOrEmpty(i)).Select(i => i!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var clean = Clean(baseId);
        if (!used.Contains(clean)) return clean;
        for (var n = 2; ; n++)
        {
            var digits = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var candidate = clean[..Math.Min(clean.Length, MaxTestIdLength - digits.Length)] + digits;
            if (!used.Contains(candidate)) return candidate;
        }
    }

    // ASCII letters and digits only, first character a lower-case letter ("test" when nothing is left), cut to 40.
    private static string Clean(string? id)
    {
        var sb = new StringBuilder();
        foreach (var c in id ?? string.Empty) if (c < 128 && char.IsLetterOrDigit(c)) sb.Append(c);
        var clean = sb.ToString();
        if (clean.Length == 0) clean = "test";
        else if (!char.IsAsciiLetterLower(clean[0]))
            clean = char.IsAsciiLetterUpper(clean[0]) ? char.ToLowerInvariant(clean[0]) + clean[1..] : "test" + clean;
        return clean.Length > MaxTestIdLength ? clean[..MaxTestIdLength] : clean;
    }
}
