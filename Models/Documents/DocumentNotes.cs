using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Records;

namespace Olympus_2.Models.Documents;

/// <summary>
/// One note on a page of a Resources document (RES.11; glossary: document note): the record comment it is kept as, its page, the
/// passage it highlights (optional) and its text. Shared notes are seen by every staff account, a private one only by its author.
/// </summary>
public sealed record DocumentNote(RecordComment Comment, int? Page, string? Quote, string Text)
{
    public long Id => Comment.Id;
    public bool IsPrivate => Comment.IsPrivate;
    public bool HasQuote => !string.IsNullOrWhiteSpace(Quote);
    public string PageText => Page is { } p ? $"p. {p.ToString(CultureInfo.CurrentCulture)}" : "Whole document";

    /// <summary>"Dana Lee · 12 Dec 14:05 · Private".</summary>
    public string Byline => IsPrivate ? $"{Comment.Byline} · Private" : Comment.Byline;
}

/// <summary>
/// Highlights and notes on the pages of Resources documents (RES.11). No store of their own: each note is a record comment (shared
/// block #2, <see cref="RecordComments"/>) on the document (entity <see cref="DocumentLibraryTables.DocumentEntity"/>), a Comment when
/// shared or a Private note, so sync already sends a private note only to its author's computers. The page and the highlighted passage
/// are the first lines of the comment's text: <c>[p12]</c>, then <c>&gt; quoted text</c>, then the note.
/// </summary>
public static partial class DocumentNotes
{
    /// <summary>The longest highlighted passage kept.</summary>
    public const int MaxQuoteLength = 500;

    /// <summary>The notes on a document that <paramref name="viewerId"/> may see, by page (whole-document notes first), oldest first.</summary>
    public static List<DocumentNote> Of(int resourceId, int? viewerId) =>
        RecordComments.Get(DocumentLibraryTables.DocumentEntity, resourceId, viewerId)
            .Select(Parse)
            .OrderBy(n => n.Page ?? 0).ThenBy(n => n.Comment.CreatedAt).ThenBy(n => n.Id)
            .ToList();

    /// <summary>Adds a note by <paramref name="author"/> (staff only) on <paramref name="page"/> (null: the whole document).</summary>
    public static DocumentNote Add(int resourceId, int? page, string? quote, string text, bool shared, User author)
    {
        if (string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(quote)) throw new InvalidOperationException("Write a note first.");
        var comment = RecordComments.Add(DocumentLibraryTables.DocumentEntity, resourceId, shared ? CommentKind.Comment : CommentKind.Private,
            Format(page, quote, text), author);
        return Parse(comment);
    }

    /// <summary>Deletes a note; only its author or an administrator may.</summary>
    public static void Delete(long noteId, User actor) => RecordComments.Delete(noteId, actor);

    /// <summary>The stored text of a note (pure).</summary>
    public static string Format(int? page, string? quote, string? text)
    {
        var lines = new List<string>();
        if (page is > 0) lines.Add($"[p{page.Value.ToString(CultureInfo.InvariantCulture)}]");
        var cleanQuote = OneLine(quote);
        if (cleanQuote.Length > 0) lines.Add("> " + (cleanQuote.Length > MaxQuoteLength ? cleanQuote[..MaxQuoteLength] : cleanQuote));
        var body = (text ?? string.Empty).Trim();
        if (body.Length > 0) lines.Add(body);
        return string.Join("\n", lines);
    }

    /// <summary>A record comment read back as a note (pure): a text without the page line is a whole-document note.</summary>
    public static DocumentNote Parse(RecordComment comment)
    {
        var rest = comment.Body.Replace("\r\n", "\n");
        int? page = null;
        string? quote = null;
        var match = PageLine().Match(rest);
        if (match.Success)
        {
            page = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            rest = rest[match.Length..];
        }
        if (rest.StartsWith("> ", StringComparison.Ordinal))
        {
            var end = rest.IndexOf('\n');
            quote = (end < 0 ? rest[2..] : rest[2..end]).Trim();
            rest = end < 0 ? string.Empty : rest[(end + 1)..];
        }
        return new DocumentNote(comment, page, quote, rest.Trim());
    }

    /// <summary>The pages that have notes, with how many (the viewer marks them in the page strip).</summary>
    public static Dictionary<int, int> CountsByPage(IEnumerable<DocumentNote> notes) =>
        notes.Where(n => n.Page is not null).GroupBy(n => n.Page!.Value).ToDictionary(g => g.Key, g => g.Count());

    private static string OneLine(string? text) => Regex.Replace((text ?? string.Empty).Trim(), @"\s+", " ");

    [GeneratedRegex(@"^\[p(\d{1,6})\]\n?")]
    private static partial Regex PageLine();
}
