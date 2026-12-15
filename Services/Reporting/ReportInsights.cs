using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// The report context's reads of <see cref="ResultInsights"/>: previous values, the near-limit band of the template, the findings
/// sentence values and what changed since the previous test session. Shared by the blocks and the <c>{findings.*}</c> tokens.
/// </summary>
public static class ReportInsights
{
    /// <summary>The colour of a near-limit mark (amber).</summary>
    public const string NearLimitColor = "#B54708";

    /// <summary>The words of a near-limit mark.</summary>
    public const string NearLimitText = "Near limit";

    /// <summary>The value the test was last measured at: the result's own, else the previous test session's result of the same test.</summary>
    public static double? PreviousValue(TestResult r, ReportContext context)
    {
        if (r.PreviousValue is { } own) return own;
        var results = context.Previous?.Results;
        if (results is null) return null;
        var ids = context.Suite?.IdsOf(r.TestId) ?? new[] { r.TestId };
        return results.Where(x => ids.Contains(x.TestId, StringComparer.OrdinalIgnoreCase) && x.ResultValue is not null)
            .Select(x => x.ResultValue).FirstOrDefault();
    }

    /// <summary>The previous test session's result of the same test (a suite's renamed ids count), or null.</summary>
    public static TestResult? PreviousResult(TestResult r, ReportContext context)
    {
        var results = context.Previous?.Results;
        if (results is null) return null;
        var ids = context.Suite?.IdsOf(r.TestId) ?? new[] { r.TestId };
        return results.FirstOrDefault(x => ids.Contains(x.TestId, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>True when the result passes near its limit under the template's near-limit band (RPT.12).</summary>
    public static bool IsNearLimit(TestResult r, ReportContext context) =>
        ResultInsights.IsNearLimit(r, context.Layout.Styles.NearLimitPercent);

    /// <summary>The results that need attention: failures and near-limit passes.</summary>
    public static IReadOnlyList<TestResult> NeedingAttention(ReportContext context) =>
        ResultInsights.NeedingAttention(context.Session.Results, context.Layout.Styles.NearLimitPercent);

    /// <summary>The largest change since the previous test session, or null.</summary>
    public static ResultChange? LargestChange(ReportContext context) =>
        ResultInsights.Largest(context.Session.Results.Select(r => ResultInsights.Change(r, PreviousValue(r, context))));

    /// <summary>The new fails and recovered tests since the previous test session.</summary>
    public static SessionChanges Changes(ReportContext context) =>
        ResultInsights.Compare(context.Session.Results, context.Previous?.Results, id => context.Suite?.IdsOf(id) ?? new[] { id });

    /// <summary>The value of a <c>{findings.*}</c> or <c>{previous.*}</c> token, or null when the name is not one of them.</summary>
    internal static string? TokenValue(string name, ReportContext context)
    {
        string Count(int n) => n.ToString(CultureInfo.CurrentCulture);
        return name switch
        {
            "findings.testCount" => Count(ResultInsights.Judged(context.Session.Results).Count),
            "findings.attentionCount" => Count(NeedingAttention(context).Count),
            "findings.nearLimitCount" => Count(context.Session.Results.Count(r => IsNearLimit(r, context))),
            "findings.worstName" => LargestChange(context)?.Result.TestName ?? string.Empty,
            "findings.worstChange" => LargestChange(context)?.ChangeText ?? string.Empty,
            "findings.newFailCount" => Count(Changes(context).NewFails.Count),
            "findings.recoveredCount" => Count(Changes(context).Recovered.Count),
            "previous.date" => context.Previous is { } previous
                ? previous.TestDate.ToString("d", CultureInfo.CurrentCulture) + (previous.IsImported ? " (imported)" : string.Empty) : string.Empty,
            _ => null
        };
    }

    /// <summary>The token names <see cref="TokenValue"/> answers.</summary>
    public static IReadOnlyList<string> TokenNames { get; } = new[]
    {
        "findings.testCount", "findings.attentionCount", "findings.nearLimitCount", "findings.worstName", "findings.worstChange",
        "findings.newFailCount", "findings.recoveredCount", "previous.date"
    };

    /// <summary>The count tokens among them: a zero drops an optional segment, as the session counts do.</summary>
    internal static bool IsCount(string name) => name.StartsWith("findings.", StringComparison.Ordinal) && name.EndsWith("Count", StringComparison.Ordinal);
}
