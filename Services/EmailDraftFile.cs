using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>
/// Writes an <see cref="EmailDraft"/> as a MIME message file (<c>.eml</c>) that the mail app opens as an editable, unsent draft
/// (glossary: email draft). The header <c>X-Unsent: 1</c> makes Outlook and most other clients open it for editing with a Send
/// button; there is no From header, so the mail app's own account sends it. Nothing is sent by Olympus: no SMTP, no passwords.
/// Text headers are RFC 2047 encoded words when they are not plain ASCII; the body and attachments are base64 in 76-character
/// lines; every line ends in CRLF.
/// </summary>
public static class EmailDraftFile
{
    private const string Crlf = "\r\n";
    private const int Base64LineLength = 76;

    /// <summary>The message text. <paramref name="boundary"/> is fixed by tests; otherwise a new one.</summary>
    public static string Build(EmailDraft draft, DateTimeOffset date, string? boundary = null)
    {
        boundary ??= "=_Olympus_" + Guid.NewGuid().ToString("N");
        var b = new StringBuilder();
        Header(b, "X-Unsent", "1");
        if (draft.To.Count > 0) Header(b, "To", Addresses(draft.To));
        if (draft.Cc.Count > 0) Header(b, "Cc", Addresses(draft.Cc));
        Header(b, "Subject", EncodeText(draft.Subject, fold: true));
        Header(b, "Date", RfcDate(date));
        Header(b, "MIME-Version", "1.0");
        Header(b, "Content-Type", $"multipart/mixed; boundary=\"{boundary}\"");
        b.Append(Crlf);
        b.Append("This is a multi-part message in MIME format.").Append(Crlf);

        b.Append("--").Append(boundary).Append(Crlf);
        Header(b, "Content-Type", "text/plain; charset=utf-8");
        Header(b, "Content-Transfer-Encoding", "base64");
        b.Append(Crlf);
        var body = draft.Body.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", Crlf, StringComparison.Ordinal);
        AppendBase64(b, Encoding.UTF8.GetBytes(body));

        foreach (var attachment in draft.Attachments)
        {
            var name = Parameter(attachment.FileName);
            b.Append("--").Append(boundary).Append(Crlf);
            Header(b, "Content-Type", $"{attachment.ContentType}; name={name}");
            Header(b, "Content-Disposition", $"attachment; filename={name}");
            Header(b, "Content-Transfer-Encoding", "base64");
            b.Append(Crlf);
            AppendBase64(b, attachment.Content);
        }

        b.Append("--").Append(boundary).Append("--").Append(Crlf);
        return b.ToString();
    }

    /// <summary>
    /// Writes the draft to a new temporary folder (never over a file the mail app may still have open) and returns its path:
    /// the subject as the file name, ".eml".
    /// </summary>
    public static string Write(EmailDraft draft, DateTimeOffset? date = null)
    {
        var path = TempReportFile.PathFor(GlobalConfig.SafeFileName(draft.Subject, "Report email") + ".eml");
        File.WriteAllText(path, Build(draft, date ?? DateTimeOffset.Now), new UTF8Encoding(false));
        return path;
    }

    private static void Header(StringBuilder b, string name, string value) => b.Append(name).Append(": ").Append(value).Append(Crlf);

    /// <summary>"Jane Doe &lt;jane@x.org&gt;, bob@y.org", the names encoded or quoted as needed.</summary>
    private static string Addresses(IEnumerable<EmailAddress> addresses) =>
        string.Join("," + Crlf + " ", addresses.Select(a => string.IsNullOrWhiteSpace(a.Name)
            ? a.Address
            : $"{Phrase(a.Name.Trim())} <{a.Address}>"));

    /// <summary>A display name: an encoded word when it is not ASCII, a quoted string when it has special characters.</summary>
    private static string Phrase(string name)
    {
        if (!IsAscii(name)) return EncodeText(name, fold: false);
        return name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '/' or '=' or '?' or '^' or '_' or '`' or '{' or '|' or '}' or '~')
            ? name
            : Quoted(name);
    }

    /// <summary>A parameter value (a file name): quoted, with RFC 2047 encoded words inside when it is not ASCII (what Outlook and Thunderbird read).</summary>
    private static string Parameter(string value) =>
        IsAscii(value) ? Quoted(value) : "\"" + EncodeText(value, fold: false) + "\"";

    private static string Quoted(string value) =>
        "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static bool IsAscii(string text) => text.All(c => c is >= ' ' and <= '~');

    /// <summary>
    /// Plain ASCII as it is; otherwise RFC 2047 "B" encoded words of UTF-8, each at most 75 characters and never splitting a
    /// character, separated by a folded line (<paramref name="fold"/>) or a space.
    /// </summary>
    internal static string EncodeText(string text, bool fold)
    {
        if (IsAscii(text)) return text;
        const int maxBytes = 45;   // 45 bytes → 60 base64 characters + "=?utf-8?B?" + "?=" = 72
        var words = new List<string>();
        var chunk = new StringBuilder();
        var chunkBytes = 0;
        var e = StringInfo.GetTextElementEnumerator(text);
        while (e.MoveNext())
        {
            var element = e.GetTextElement();
            var bytes = Encoding.UTF8.GetByteCount(element);
            if (chunkBytes + bytes > maxBytes && chunk.Length > 0)
            {
                words.Add(Word(chunk.ToString()));
                chunk.Clear();
                chunkBytes = 0;
            }

            chunk.Append(element);
            chunkBytes += bytes;
        }

        if (chunk.Length > 0) words.Add(Word(chunk.ToString()));
        return string.Join(fold ? Crlf + " " : " ", words);

        static string Word(string part) => "=?utf-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(part)) + "?=";
    }

    private static void AppendBase64(StringBuilder b, byte[] content)
    {
        var text = Convert.ToBase64String(content);
        for (var i = 0; i < text.Length; i += Base64LineLength)
            b.Append(text, i, Math.Min(Base64LineLength, text.Length - i)).Append(Crlf);
    }

    /// <summary>"Tue, 08 Dec 2026 14:05:00 +0100".</summary>
    internal static string RfcDate(DateTimeOffset date)
    {
        var offset = date.Offset;
        var sign = offset < TimeSpan.Zero ? "-" : "+";
        var abs = offset.Duration();
        return date.ToString("ddd, dd MMM yyyy HH:mm:ss", CultureInfo.InvariantCulture) +
               $" {sign}{abs.Hours.ToString("00", CultureInfo.InvariantCulture)}{abs.Minutes.ToString("00", CultureInfo.InvariantCulture)}";
    }
}
