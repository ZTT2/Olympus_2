using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Reporting;

/// <summary>The names of the tokens a test report template may use in text, and a check for unknown ones.</summary>
public static class ReportTokenNames
{
    /// <summary>Every token name, without braces.</summary>
    public static IReadOnlyList<string> All { get; } = new[]
    {
        // Site
        "site.name", "site.facility", "site.address", "site.city", "site.state", "site.zip",
        // Unit
        "unit.label", "unit.make", "unit.model", "unit.serial", "unit.localId", "unit.modality", "unit.room",
        // Session
        "session.testDate", "session.testDateLong", "session.testMonthYear", "session.testYear", "session.testType", "session.status", "session.overall",
        "session.physicist", "session.version", "session.signedBy", "session.signedCredentials", "session.signedDate",
        "session.amendmentReason", "session.signedEmail", "session.physicistEmail", "session.passCount", "session.failCount", "session.recordedCount", "session.notDoneCount",
        // Suite
        "suite.name", "suite.version", "release.name",
        // Other
        "user.name", "user.credentials", "now", "page.number", "page.count"
    };

    /// <summary>A token that is not in the table, with the closest known name (within 3 edits) or null.</summary>
    public sealed record UnknownToken(string Token, string? Suggestion);

    private static readonly Regex TokenPattern = new(@"\{([^{}\s]+)\}", RegexOptions.Compiled);

    /// <summary>A unit attribute (a reference model field of the unit), such as {unit.fieldStrength}; a unit without a value prints nothing.</summary>
    private static readonly Regex UnitAttributeToken = new(@"^unit\.[A-Za-z][A-Za-z0-9]*$", RegexOptions.Compiled);

    /// <summary>The tokens in the text that are not known. Optional-segment markers and text outside braces are ignored.</summary>
    public static IReadOnlyList<UnknownToken> UnknownTokens(string text)
    {
        var result = new List<UnknownToken>();
        if (string.IsNullOrEmpty(text)) return result;
        foreach (Match m in TokenPattern.Matches(text))
        {
            var name = m.Groups[1].Value;
            if (All.Contains(name, StringComparer.Ordinal) || UnitAttributeToken.IsMatch(name)) continue;
            string? best = null;
            var bestDistance = int.MaxValue;
            foreach (var known in All)
            {
                var d = Distance(name, known);
                if (d < bestDistance) { bestDistance = d; best = known; }
            }

            result.Add(new UnknownToken(name, bestDistance <= 3 ? best : null));
        }

        return result;
    }

    private static int Distance(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }

            (prev, cur) = (cur, prev);
        }

        return prev[b.Length];
    }
}
