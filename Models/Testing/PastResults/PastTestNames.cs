using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Import;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Testing.PastResults;

/// <summary>Finds the suite test a source's test name means: the same name, id or earlier id, with or without a unit in brackets behind it. Never a near miss. Pure.</summary>
public static partial class PastTestNames
{
    [GeneratedRegex(@"^(.*\S)\s*[(\[]([^()\[\]]{1,20})[)\]]$", RegexOptions.CultureInvariant)]
    private static partial Regex NameAndBrackets();

    /// <summary>"kVp accuracy (kVp)" as ("kVp accuracy", "kVp"); a name without brackets has no second part.</summary>
    public static (string Name, string? Brackets) Split(string text) =>
        NameAndBrackets().Match(text.Trim()) is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value.Trim()) : (text.Trim(), null);

    /// <summary>
    /// The one test <paramref name="text"/> names, or null when none or several do. <paramref name="unit"/> is the text in brackets when
    /// the name matched only without it.
    /// </summary>
    public static SuiteTest? Find(string text, IReadOnlyList<SuiteTest> tests, out string? unit)
    {
        unit = null;
        var (name, brackets) = Split(text);
        if (One(text, tests) is { } exact)
        {
            // "Accuracy (%)" compares as "Accuracy", because only letters and digits count: the brackets are its unit.
            if (brackets is not null && CsvMapping.Key(name) == CsvMapping.Key(text)) unit = brackets;
            return exact;
        }

        if (brackets is null || One(name, tests) is not { } found) return null;
        unit = brackets;
        return found;
    }

    private static SuiteTest? One(string text, IReadOnlyList<SuiteTest> tests)
    {
        var key = CsvMapping.Key(text);
        if (key.Length == 0) return null;
        var named = tests.Where(t => CsvMapping.Key(t.Name) == key).ToList();
        if (named.Count == 0) named = tests.Where(t => ResolvedSuite.IdSet(t).Any(id => CsvMapping.Key(id) == key)).ToList();
        return named.Count == 1 ? named[0] : null;
    }
}
