using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Messages;

/// <summary>
/// Search inside Messages (MSG.09), pure: every word typed must appear in the row's title, its site's name, or one of its messages
/// (text or sender); the date range keeps rows with a message (or, without messages, their last activity) on those days.
/// </summary>
public static class MessageSearch
{
    /// <summary>The query's words, lower case (none for a blank query).</summary>
    public static string[] Words(string? query) => GlobalSearch.Words(query);

    /// <summary>True when the row matches the words and the date range (an empty query and no dates match everything).</summary>
    public static bool Matches(ConversationEntry entry, string siteName, IReadOnlyList<string> words, DateTime? from, DateTime? to)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (from is not null || to is not null)
        {
            bool InRange(DateTime at) => (from is not { } f || at.Date >= f.Date) && (to is not { } t || at.Date <= t.Date);
            if (entry.Messages.Count > 0 ? !entry.Messages.Any(m => InRange(m.SentDate)) : !InRange(entry.LastActivity)) return false;
        }
        if (words.Count == 0) return true;
        var fields = new List<string> { entry.Title.ToLowerInvariant(), siteName.ToLowerInvariant() };
        if (entry.Request?.Note is { } note) fields.Add(note.ToLowerInvariant());
        fields.AddRange(entry.Messages.Select(m => (m.Body + " " + m.SentByName).ToLowerInvariant()));
        return words.All(w => fields.Any(f => f.Contains(w, StringComparison.Ordinal)));
    }

    /// <summary>
    /// The text of the newest message that holds every word (or, failing that, the first word), cut around the match for the row's
    /// preview: "…the kVp on CT 2 was 3 % high…". Null when no message holds a word.
    /// </summary>
    public static string? Snippet(ConversationEntry entry, IReadOnlyList<string> words, int width = 80)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (words.Count == 0) return null;
        var message = entry.Messages.LastOrDefault(m => words.All(w => m.Body.Contains(w, StringComparison.OrdinalIgnoreCase)))
                      ?? entry.Messages.LastOrDefault(m => m.Body.Contains(words[0], StringComparison.OrdinalIgnoreCase));
        if (message is null) return null;
        var text = message.Body.ReplaceLineEndings(" ").Trim();
        var at = text.IndexOf(words[0], StringComparison.OrdinalIgnoreCase);
        var start = Math.Max(0, at - width / 3);
        var length = Math.Min(width, text.Length - start);
        var cut = text.Substring(start, length).Trim();
        return (start > 0 ? "…" : "") + cut + (start + length < text.Length ? "…" : "");
    }
}
