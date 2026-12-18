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
        "session.testDate", "session.testDateLong", "session.testMonthYear", "session.testYear", "session.testType", "session.status", "session.overall", "session.physicistCall",
        "session.physicist", "session.version", "session.signedBy", "session.signedCredentials", "session.signedDate",
        "session.amendmentReason", "session.signedEmail", "session.physicistEmail", "session.passCount", "session.failCount", "session.recordedCount", "session.notDoneCount",
        // Peer review (D306)
        "review.by", "review.date",
        // Findings and the previous test session (RPT.05, RPT.13)
        "findings.testCount", "findings.attentionCount", "findings.nearLimitCount", "findings.worstName", "findings.worstChange",
        "findings.newFailCount", "findings.recoveredCount", "previous.date", "report.verificationCode",
        // The site's primary contact (RPT.16)
        "site.contactName", "site.contactRole", "site.contactEmail", "site.contactPhone",
        // Suite
        "suite.name", "suite.version", "release.name",
        // Other
        "user.name", "user.credentials", "now", "page.number", "page.count"
    };

    /// <summary>RPT.18: the tokens of a dose report template (template kind "Dose report").</summary>
    public static IReadOnlyList<string> DoseReport { get; } = new[]
    {
        "dose.title", "dose.site", "dose.patient", "dose.patientName", "dose.mrn", "dose.examType", "dose.examDate", "dose.units",
        "dose.method", "dose.physicist", "dose.result", "dose.reference", "dose.recalculationNote"
    };

    /// <summary>RPT.18: the tokens of an annual summary template (template kind "Annual summary").</summary>
    public static IReadOnlyList<string> AnnualSummary { get; } = new[]
    {
        "annual.title", "annual.site", "annual.period", "annual.range", "annual.asOf", "annual.generated", "annual.units", "annual.tested",
        "annual.dueSoon", "annual.overdue", "annual.failedTests", "annual.sessionsWithFailures", "annual.openFollowUps", "annual.sessionCount"
    };

    /// <summary>Every token a template may use: the test report tokens, then the tokens of the template kinds.</summary>
    public static IReadOnlyList<string> Known { get; } = All.Concat(DoseReport).Concat(AnnualSummary).ToList();

    /// <summary>True for a token of a template kind (<c>dose.*</c> or <c>annual.*</c>).</summary>
    public static bool IsDocument(string name) => DoseReport.Contains(name, StringComparer.Ordinal) || AnnualSummary.Contains(name, StringComparer.Ordinal);

    /// <summary>A token that is not in the table, with the closest known name (within 3 edits) or null.</summary>
    public sealed record UnknownToken(string Token, string? Suggestion);

    private static readonly Regex TokenPattern = new(@"\{([^{}\s]+)\}", RegexOptions.Compiled);

    /// <summary>The tokens in the text that are not known. Optional-segment markers and text outside braces are ignored.</summary>
    public static IReadOnlyList<UnknownToken> UnknownTokens(string text)
    {
        var result = new List<UnknownToken>();
        if (string.IsNullOrEmpty(text)) return result;
        foreach (Match m in TokenPattern.Matches(text))
        {
            var name = m.Groups[1].Value;
            if (Known.Contains(name, StringComparer.Ordinal)) continue;
            if (IsUnitAttribute(name)) continue;
            string? best = null;
            var bestDistance = int.MaxValue;
            foreach (var known in Known)
            {
                var d = Distance(name, known);
                if (d < bestDistance) { bestDistance = d; best = known; }
            }

            result.Add(new UnknownToken(name, bestDistance <= 3 ? best : null));
        }

        return result;
    }

    /// <summary>True for <c>unit.key</c> where key is a reference model field of some modality (such as an accreditation number the summary page prints).</summary>
    public static bool IsUnitAttribute(string name) =>
        name.StartsWith("unit.", StringComparison.Ordinal) && name.Length > 5
        && ModalityGroup.All.Any(g => ReferenceModelSchema.AllFieldsFor(g.Name).Any(f => string.Equals(f.Key, name[5..], StringComparison.Ordinal)));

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
