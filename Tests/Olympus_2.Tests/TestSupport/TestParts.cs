using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Olympus_2.Tests.TestSupport;

/// <summary>
/// A slow test split into methods that each take a part of its cases, because tools/Run-Tests.ps1 deals out whole methods (a theory's
/// rows stay together). The method's name says its part (<c>…_part_2_of_5</c>) and the part is read from that name, so a method cannot
/// run another part than it says. Every fifth case goes to the same part, so a case added to the list later is always in one.
/// <see cref="TestPartsTests"/> checks that no part is missing.
/// </summary>
internal static partial class TestParts
{
    [GeneratedRegex(@"^(?<test>.+)_part_(?<part>\d+)_of_(?<parts>\d+)$", RegexOptions.ExplicitCapture)]
    private static partial Regex PartName();

    /// <summary>The test, part and number of parts in a method name; null for a test that is not split.</summary>
    public static (string Test, int Part, int Parts)? Parse(string method) =>
        PartName().Match(method) is { Success: true } m
            ? (m.Groups["test"].Value, int.Parse(m.Groups["part"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["parts"].Value, CultureInfo.InvariantCulture))
            : null;

    /// <summary>The cases of part <paramref name="part"/> (from 1) of <paramref name="parts"/>.</summary>
    public static IReadOnlyList<T> Of<T>(IEnumerable<T> all, int part, int parts)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(part, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(part, parts);
        return all.Where((_, i) => i % parts == part - 1).ToList();
    }

    /// <summary>The cases of the test method named <paramref name="method"/>.</summary>
    public static IReadOnlyList<T> Of<T>(IEnumerable<T> all, string method) =>
        Parse(method) is var (_, part, parts) ? Of(all, part, parts) : throw new ArgumentException($"{method} does not end in _part_N_of_M", nameof(method));
}
