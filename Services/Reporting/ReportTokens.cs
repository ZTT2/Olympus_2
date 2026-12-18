using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services.Reporting;

/// <summary>The kind of a piece of expanded text: plain text or one of the two page tokens.</summary>
public enum TextSegmentKind
{
    /// <summary>Plain text.</summary>
    Text,

    /// <summary>The current page number.</summary>
    PageNumber,

    /// <summary>The number of pages.</summary>
    PageCount
}

/// <summary>A piece of expanded text.</summary>
public sealed record TextSegment(TextSegmentKind Kind, string Text);

/// <summary>Replaces tokens in the text of a test report template with values from the report context.</summary>
public static class ReportTokens
{
    private const string PageNumberToken = "{page.number}";
    private const string PageCountToken = "{page.count}";

    private static readonly Regex SegmentPattern = new(@"\[\[(.*?)\]\]", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex TokenPattern = new(@"\{([^{}\s]+)\}", RegexOptions.Compiled);

    private static readonly HashSet<string> CountTokens = new(StringComparer.Ordinal)
    {
        "session.passCount", "session.failCount", "session.recordedCount", "session.notDoneCount"
    };

    private static readonly IReadOnlyDictionary<string, Func<ReportContext, string?>> Values = BuildValues();

    /// <summary>Expands the tokens and optional segments; {page.number} and {page.count} stay in the output.</summary>
    public static string Expand(string text, ReportContext context)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        if (text.IndexOf('{') < 0 && text.IndexOf("[[", StringComparison.Ordinal) < 0) return text;

        var result = new StringBuilder();
        var last = 0;
        foreach (Match segment in SegmentPattern.Matches(text))
        {
            result.Append(ExpandRun(text[last..segment.Index], context, false, out _));
            var inner = ExpandRun(segment.Groups[1].Value, context, true, out var dropped);
            if (!dropped) result.Append(inner);
            last = segment.Index + segment.Length;
        }

        result.Append(ExpandRun(text[last..], context, false, out _));
        return result.ToString();
    }

    /// <summary>
    /// The same token syntax for text that is not a test report (letters and notices, shared block 9): <c>{name}</c> takes
    /// <paramref name="value"/>(name), and an optional segment <c>[[…]]</c> is dropped when one of its tokens is empty or unknown.
    /// An unknown token outside a segment stays as typed, so a mistake shows.
    /// </summary>
    public static string ExpandWith(string text, Func<string, string?> value)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var result = new StringBuilder();
        var last = 0;
        foreach (Match segment in SegmentPattern.Matches(text))
        {
            result.Append(ExpandRunWith(text[last..segment.Index], value, out _));
            var inner = ExpandRunWith(segment.Groups[1].Value, value, out var dropped);
            if (!dropped) result.Append(inner);
            last = segment.Index + segment.Length;
        }

        result.Append(ExpandRunWith(text[last..], value, out _));
        return result.ToString();
    }

    private static string ExpandRunWith(string run, Func<string, string?> value, out bool dropped)
    {
        var anyDropped = false;
        var expanded = TokenPattern.Replace(run, match =>
        {
            if (value(match.Groups[1].Value) is not { } text)
            {
                anyDropped = true;
                return match.Value;
            }

            if (string.IsNullOrWhiteSpace(text)) anyDropped = true;
            return text;
        });
        dropped = anyDropped;
        return expanded;
    }

    /// <summary>Splits expanded text around the two page tokens.</summary>
    public static IReadOnlyList<TextSegment> Segments(string expanded)
    {
        var result = new List<TextSegment>();
        var position = 0;
        while (position < expanded.Length)
        {
            var number = expanded.IndexOf(PageNumberToken, position, StringComparison.Ordinal);
            var count = expanded.IndexOf(PageCountToken, position, StringComparison.Ordinal);
            if (number < 0 && count < 0)
            {
                result.Add(new TextSegment(TextSegmentKind.Text, expanded[position..]));
                break;
            }

            var isNumber = number >= 0 && (count < 0 || number < count);
            var at = isNumber ? number : count;
            if (at > position) result.Add(new TextSegment(TextSegmentKind.Text, expanded[position..at]));
            result.Add(isNumber
                ? new TextSegment(TextSegmentKind.PageNumber, PageNumberToken)
                : new TextSegment(TextSegmentKind.PageCount, PageCountToken));
            position = at + (isNumber ? PageNumberToken.Length : PageCountToken.Length);
        }

        return result;
    }

    /// <summary>
    /// Expands the tokens of one run of text. Inside a segment, an empty or unknown token, or a zero count,
    /// sets <paramref name="dropped"/>; outside a segment a zero count prints "0".
    /// </summary>
    private static string ExpandRun(string run, ReportContext context, bool inSegment, out bool dropped)
    {
        var anyDropped = false;
        var expanded = TokenPattern.Replace(run, match =>
        {
            if (match.Value is PageNumberToken or PageCountToken) return match.Value;

            var name = match.Groups[1].Value;
            string? raw;
            if (Values.TryGetValue(name, out var get)) raw = get(context);
            else if (ReportInsights.TokenValue(name, context) is { } insight) raw = insight;
            else if (ReportTokenNames.IsDocument(name)) raw = context.DocumentValues.TryGetValue(name, out var document) ? document : string.Empty;
            else if (UnitAttributeText(name, context) is { } attribute) raw = attribute;
            else
            {
                anyDropped |= inSegment;
                return match.Value;
            }

            var value = raw ?? string.Empty;
            if (inSegment && (CountTokens.Contains(name) || ReportInsights.IsCount(name)) && value == "0") value = string.Empty;
            if (string.IsNullOrWhiteSpace(value)) anyDropped |= inSegment;
            return value;
        });

        dropped = anyDropped;
        return expanded;
    }

    private static IReadOnlyDictionary<string, Func<ReportContext, string?>> BuildValues() =>
        new Dictionary<string, Func<ReportContext, string?>>(StringComparer.Ordinal)
        {
            // Site
            ["site.name"] = c => c.Site.Name,
            ["site.facility"] = c => c.Site.FacilityName,
            ["site.address"] = c => Join(c.Site.AddressLine1, c.Site.AddressLine2),
            ["site.city"] = c => c.Site.City,
            ["site.state"] = c => c.Site.State,
            ["site.zip"] = c => c.Site.ZIP,
            ["site.contactName"] = c => c.SiteContact?.Name,
            ["site.contactRole"] = c => c.SiteContact?.Role,
            ["site.contactEmail"] = c => c.SiteContact?.Email,
            ["site.contactPhone"] = c => c.SiteContact?.Phone,

            // Unit
            ["unit.label"] = c => ExportService.UnitLabel(c.Unit),
            ["unit.make"] = c => c.Unit.Make,
            ["unit.model"] = c => c.Unit.Model,
            ["unit.serial"] = c => c.Unit.SerialNumber,
            ["unit.localId"] = c => c.Unit.LocalID,
            ["unit.modality"] = c => c.Unit.Modality,
            ["unit.room"] = c => c.Unit.Room,

            // Session
            ["session.testDate"] = c => c.Session.TestDate.ToString("d", CultureInfo.CurrentCulture),
            ["session.testMonthYear"] = c => c.Session.TestDate.ToString("MMMM yyyy", CultureInfo.CurrentCulture),
            ["session.testYear"] = c => c.Session.TestDate.ToString("yyyy", CultureInfo.InvariantCulture),
            ["session.testDateLong"] = c => c.Session.TestDate.ToString("D", CultureInfo.CurrentCulture),
            ["session.testType"] = c => c.Session.TestType,
            ["session.status"] = c => c.Session.Status,
            ["session.overall"] = c => c.Session.OverallResult ?? TestStatus.Incomplete,
            ["session.physicistCall"] = c => c.Session.PhysicistCall?.Text ?? string.Empty,
            ["session.physicist"] = c => c.Session.Physicist,
            ["session.version"] = c => c.Session.Version.ToString(CultureInfo.CurrentCulture),
            ["session.signedBy"] = c => c.Session.SignedBy,
            ["session.signedCredentials"] = c => c.Session.SignedCredentials,
            ["session.signedDate"] = c => c.Session.SignedDate is { } signed
                ? signed.ToLocalTime().ToString("f", CultureInfo.CurrentCulture)
                : string.Empty,
            ["session.amendmentReason"] = c => c.Session.AmendmentReason,
            ["session.signedEmail"] = c => c.SignedEmail,
            ["session.physicistEmail"] = c => c.PhysicistEmail,
            ["session.passCount"] = c => Count(c, r => r.Status == TestStatus.Pass),
            ["session.failCount"] = c => Count(c, r => r.Status == TestStatus.Fail),
            ["session.recordedCount"] = c => Count(c, r => r.Status == TestStatus.Recorded),
            ["session.notDoneCount"] = c => Count(c, r => r.Status == TestStatus.Incomplete || r.Status == TestStatus.NotPerformed),

            // Peer review (D306): empty without an approved review
            ["review.by"] = c => c.Review?.ReviewedBy,
            ["review.date"] = c => c.Review?.ReviewedDate.ToString("d", CultureInfo.CurrentCulture),

            // Suite
            ["suite.name"] = c => c.Session.ProtocolName,
            ["suite.version"] = c => c.Session.ProtocolVersion.ToString(CultureInfo.CurrentCulture),
            ["release.name"] = c => c.ReleaseName,
            ["report.verificationCode"] = c => ReportVerification.Code(c.Session),

            // Other
            ["user.name"] = c => c.UserName,
            ["user.credentials"] = c => c.UserCredentials,
            ["now"] = c => c.Now.ToString("g", CultureInfo.CurrentCulture),
        };

    /// <summary>
    /// The text of a unit attribute for a <c>{unit.key}</c> token that is not one of the fixed unit tokens (for example an accreditation
    /// number a modality's summary page prints); empty when the unit has no value. Null when the token is not a unit attribute token.
    /// </summary>
    private static string? UnitAttributeText(string token, ReportContext context)
    {
        if (!ReportTokenNames.IsUnitAttribute(token)) return null;
        if (!ReportPageData.UnitValues(context).TryGetValue(token[5..], out var attribute) || attribute.Value is not { } value) return string.Empty;
        if (value.IsText) return value.Text;
        if (value.IsBoolean) return value.Boolean ? "Yes" : "No";
        return value.IsNumber ? value.Number.ToString("G", CultureInfo.InvariantCulture) : string.Empty;
    }

    private static string Count(ReportContext context, Func<Olympus_2.Models.Testing.TestResult, bool> match) =>
        context.Session.Results.Count(match).ToString(CultureInfo.CurrentCulture);

    private static string Join(string? first, string? second) =>
        string.Join(", ", new[] { first, second }.Where(part => !string.IsNullOrWhiteSpace(part)));
}
