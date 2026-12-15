using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using Olympus_2.Services;

namespace Olympus_2.Models.Lists;

/// <summary>
/// A <see cref="ListSnapshot"/> as clipboard text (QOL Q3): tab-separated text with the headers (pastes into Excel as cells) and an
/// HTML table (pastes into Outlook and Word as a formatted table). Cells that a spreadsheet could read as a formula (a leading =, +, -
/// or @) are guarded as the CSV exports guard them, and HTML is escaped.
/// </summary>
public static class ListClipboardText
{
    /// <summary>One cell as text for a tab-separated line: tabs and line breaks become spaces, a formula start is guarded.</summary>
    public static string Cell(string? value)
    {
        var text = (value ?? string.Empty).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        return CsvWriter.Guard(text);
    }

    /// <summary>Tab-separated text: the headers first, then one line per row.</summary>
    public static string Tsv(ListSnapshot list)
    {
        var text = new StringBuilder();
        text.Append(string.Join('\t', ConvertAll(list.Headers))).Append("\r\n");
        foreach (var row in list.Rows) text.Append(string.Join('\t', ConvertAll(row))).Append("\r\n");
        return text.ToString();
    }

    private static IEnumerable<string> ConvertAll(IReadOnlyList<string> cells)
    {
        foreach (var cell in cells) yield return Cell(cell);
    }

    /// <summary>An HTML fragment: a table with a header row; numbers are aligned right; every cell is HTML-escaped.</summary>
    public static string HtmlTable(ListSnapshot list)
    {
        var numeric = new bool[list.Headers.Count];
        for (var c = 0; c < numeric.Length; c++) numeric[c] = list.IsNumeric(c);
        var html = new StringBuilder();
        html.Append("<table border=\"1\" cellspacing=\"0\" cellpadding=\"4\" style=\"border-collapse:collapse;font-family:Calibri,Arial,sans-serif;font-size:11pt\">");
        html.Append("<thead><tr style=\"background:#F4F4F5\">");
        foreach (var header in list.Headers) html.Append("<th align=\"left\">").Append(Escape(header)).Append("</th>");
        html.Append("</tr></thead><tbody>");
        foreach (var row in list.Rows)
        {
            html.Append("<tr>");
            for (var c = 0; c < list.Headers.Count; c++)
            {
                var value = c < row.Count ? row[c] : string.Empty;
                html.Append(numeric[c] ? "<td align=\"right\">" : "<td>").Append(Escape(CsvWriter.Guard(value))).Append("</td>");
            }

            html.Append("</tr>");
        }

        html.Append("</tbody></table>");
        return html.ToString();
    }

    private static string Escape(string? text) => WebUtility.HtmlEncode(text ?? string.Empty);

    /// <summary>
    /// The Windows clipboard's "HTML Format" (CF_HTML) text around <paramref name="fragment"/>: a header whose offsets count UTF-8
    /// bytes, then the document. Use the UTF-8 bytes of the result.
    /// </summary>
    public static string CfHtml(string fragment)
    {
        const string startMark = "<!--StartFragment-->", endMark = "<!--EndFragment-->";
        var prefix = "<html><body>" + startMark;
        var suffix = endMark + "</body></html>";
        const string headerTemplate = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        var headerLength = Encoding.UTF8.GetByteCount(string.Format(CultureInfo.InvariantCulture, headerTemplate, 0, 0, 0, 0));
        var startHtml = headerLength;
        var startFragment = startHtml + Encoding.UTF8.GetByteCount(prefix);
        var endFragment = startFragment + Encoding.UTF8.GetByteCount(fragment);
        var endHtml = endFragment + Encoding.UTF8.GetByteCount(suffix);
        return string.Format(CultureInfo.InvariantCulture, headerTemplate, startHtml, endHtml, startFragment, endFragment)
               + prefix + fragment + suffix;
    }

    /// <summary>The toast after a copy: "Copied 3 rows with headers".</summary>
    public static string CopiedText(int rows) => $"Copied {rows.Plural("row")} with headers";
}
