using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// The testing dialog's suite notices in short: the many "included because this unit has no value for …" lines (one per test whose
/// condition reads an empty unit field) become one summary line, with the lines themselves as details; every other notice stays as
/// it is.
/// </summary>
public static partial class SuiteNoticeSummary
{
    // SuiteTestEvaluator: a live applies condition that reads an empty unit field (E310).
    [GeneratedRegex("^'(?<test>.+)' applies because its applies condition could not be evaluated: This unit has no value for \"(?<field>[^\"]+)\"\\.$")]
    private static partial Regex AppliesNoValue();

    // SuiteResolver: a when condition that reads an empty unit field.
    [GeneratedRegex("^'(?<test>.+)' was included because this unit has no value for '(?<field>[^']+)'\\.$")]
    private static partial Regex IncludedNoValue();

    /// <summary>
    /// The notice text to show and the details behind its summary line (empty when nothing was summarised). Two or more "no value"
    /// lines become "6 tests are included because this unit has no value for Selectable timer, AEC (wall)" in place of the first of
    /// them; one stays as written.
    /// </summary>
    public static (string Text, string Details) Collapse(IReadOnlyList<string> notices)
    {
        var matched = new List<(string Line, string Test, string Field)>();
        foreach (var line in notices)
            if ((AppliesNoValue().Match(line) is { Success: true } a ? a : IncludedNoValue().Match(line)) is { Success: true } m)
                matched.Add((line, m.Groups["test"].Value, m.Groups["field"].Value));
        if (matched.Count < 2) return (string.Join("\n", notices), string.Empty);

        var tests = matched.Select(m => m.Test).Distinct().Count();
        var fields = string.Join(", ", matched.Select(m => m.Field).Distinct());
        var summary = $"{tests} tests are included because this unit has no value for {fields}.";
        var shown = new List<string>();
        foreach (var line in notices)
            if (line == matched[0].Line) shown.Add(summary);
            else if (matched.All(m => m.Line != line)) shown.Add(line);

        return (string.Join("\n", shown), string.Join("\n", matched.Select(m => m.Line)));
    }
}
