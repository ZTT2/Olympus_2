using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Messages;

/// <summary>
/// One account's own marks on the rows of the Messages page, on this computer (MSG.08, MSG.12, MSG.13): the rows it flagged, the
/// rows it marked unread, the rows it muted (and when) and its unsent drafts. Keyed by the row's key ("c:12", "r:7", "f:31").
/// Local to the computer and never synced (<c>Services.Notifications.MessageMarkStore</c>, <c>messages.json</c>).
/// </summary>
public sealed class MessageMarks
{
    /// <summary>The longest draft kept per row.</summary>
    public const int MaxDraftLength = 10_000;

    public List<string> Flagged { get; set; } = new();

    public List<string> MarkedUnread { get; set; } = new();

    /// <summary>The muted rows and when each was muted.</summary>
    public Dictionary<string, DateTime> Muted { get; set; } = new();

    /// <summary>The unsent text of each row's message box (MSG.08).</summary>
    public Dictionary<string, string> Drafts { get; set; } = new();

    /// <summary>The account turned the context rail beside a conversation off (MSG.01, a view option).</summary>
    public bool HidesContextRail { get; set; }

    public bool IsFlagged(string key) => Flagged.Contains(key);

    public bool IsMarkedUnread(string key) => MarkedUnread.Contains(key);

    public bool IsMutedRow(string key) => Muted.ContainsKey(key);

    public string? DraftOf(string key) => Drafts.TryGetValue(key, out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    /// <summary>Flags or unflags a row; true when something changed.</summary>
    public bool SetFlagged(string key, bool flagged) => Set(Flagged, key, flagged);

    /// <summary>Marks a row unread (or clears the mark when it is opened); true when something changed.</summary>
    public bool SetMarkedUnread(string key, bool unread) => Set(MarkedUnread, key, unread);

    /// <summary>Mutes a row from <paramref name="now"/>, or unmutes it; true when something changed.</summary>
    public bool SetMuted(string key, bool muted, DateTime now)
    {
        if (muted == Muted.ContainsKey(key)) return false;
        if (muted) Muted[key] = now;
        else Muted.Remove(key);
        return true;
    }

    /// <summary>Keeps (or, when blank, forgets) a row's draft; true when something changed.</summary>
    public bool SetDraft(string key, string? text)
    {
        var kept = string.IsNullOrWhiteSpace(text) ? null : text.Length > MaxDraftLength ? text[..MaxDraftLength] : text;
        if (kept is null) return Drafts.Remove(key);
        if (Drafts.TryGetValue(key, out var before) && before == kept) return false;
        Drafts[key] = kept;
        return true;
    }

    /// <summary>
    /// True when the row is muted and nothing new happened to its request or follow-up since (MSG.13): a muted row stops the bell
    /// for its messages until a new request step or follow-up step appears.
    /// </summary>
    public bool Silences(ConversationEntry entry) =>
        Muted.TryGetValue(entry.Key, out var since) && (entry.CaseChangedAt is not { } changed || changed <= since);

    /// <summary>Forgets marks of rows that no longer exist (a deleted site), so the file does not grow forever.</summary>
    public bool Prune(IReadOnlySet<string> keys)
    {
        var changed = Flagged.RemoveAll(k => !keys.Contains(k)) + MarkedUnread.RemoveAll(k => !keys.Contains(k)) > 0;
        foreach (var key in Muted.Keys.Where(k => !keys.Contains(k)).ToList()) changed |= Muted.Remove(key);
        foreach (var key in Drafts.Keys.Where(k => !keys.Contains(k)).ToList()) changed |= Drafts.Remove(key);
        return changed;
    }

    private static bool Set(List<string> list, string key, bool on)
    {
        if (on == list.Contains(key)) return false;
        if (on) list.Add(key);
        else list.Remove(key);
        return true;
    }
}
