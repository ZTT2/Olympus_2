using System;
using System.Collections.Generic;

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

    /// <summary>Expands the tokens and optional segments; {page.number} and {page.count} stay in the output.</summary>
    public static string Expand(string text, ReportContext context) => throw new NotImplementedException();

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
}
