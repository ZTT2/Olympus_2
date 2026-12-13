using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Records;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Comments pinned to one test of a test session (TST.15, the peer review mode): record comments (shared block 2) on the session,
/// each starting with the test it is pinned to ("[test:ctdi] Recheck the chamber position"). The session is the record, so the
/// comment syncs with the session's Uid and needs no new table; the marker is read back here and never shown.
/// </summary>
public static class TestComments
{
    /// <summary>The record the comments are on: the session, named as the audit trail names it.</summary>
    public const string Entity = "TestSession";

    private static readonly Regex Marker = new(@"^\[test:(?<id>[^\]\r\n]{1,80})\]\s?", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    /// <summary>The stored text of a comment pinned to <paramref name="testId"/>.</summary>
    public static string Pin(string testId, string text) => $"[test:{testId.Trim()}] {(text ?? string.Empty).Trim()}";

    /// <summary>The test a stored comment is pinned to (null for a comment on the whole session) and its text without the marker.</summary>
    public static (string? TestId, string Text) Split(string body)
    {
        var match = Marker.Match(body ?? string.Empty);
        return match.Success ? (match.Groups["id"].Value, body![match.Length..]) : (null, body ?? string.Empty);
    }

    /// <summary>A comment as a test card shows it: the text without the marker.</summary>
    public static RecordComment Shown(RecordComment comment) => comment with { Body = Split(comment.Body).Text };

    /// <summary>The comments of a session pinned to its tests, by test id (case-insensitive), oldest first, as the card shows them.</summary>
    public static Dictionary<string, List<RecordComment>> Group(IEnumerable<RecordComment> comments)
    {
        var byTest = new Dictionary<string, List<RecordComment>>(StringComparer.OrdinalIgnoreCase);
        foreach (var comment in comments.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id))
        {
            if (Split(comment.Body).TestId is not { } id) continue;
            if (!byTest.TryGetValue(id, out var list)) byTest[id] = list = new List<RecordComment>();
            list.Add(Shown(comment));
        }

        return byTest;
    }

    /// <summary>The comments pinned to the tests of session <paramref name="sessionId"/> that <paramref name="viewerId"/> may see.</summary>
    public static Dictionary<string, List<RecordComment>> ForSession(int sessionId, int? viewerId)
    {
        RecordComments.CreateTables();
        return Group(RecordComments.Get(Entity, sessionId, viewerId));
    }

    /// <summary>Adds a comment pinned to <paramref name="testId"/> of session <paramref name="sessionId"/>; returns it as the card shows it.</summary>
    public static RecordComment Add(int sessionId, string testId, string text, User author)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("Write a comment first.");
        RecordComments.CreateTables();
        return Shown(RecordComments.Add(Entity, sessionId, CommentKind.Comment, Pin(testId, text), author));
    }

    /// <summary>
    /// A comment as a notice shows it (the bell's mention notices): a comment pinned to a test starts with the test's name from
    /// the session ("CTDI: Recheck the chamber position") in place of the stored marker; any other comment is unchanged.
    /// </summary>
    public static RecordComment ForNotice(RecordComment comment)
    {
        if (!string.Equals(comment.Entity, Entity, StringComparison.Ordinal)) return comment;
        var (testId, text) = Split(comment.Body);
        if (testId is null) return comment;
        var name = TestManager.GetSession(comment.EntityId)?.Results
            .FirstOrDefault(r => string.Equals(r.TestId, testId, StringComparison.OrdinalIgnoreCase))?.TestName;
        return comment with { Body = $"{(string.IsNullOrWhiteSpace(name) ? testId : name)}: {text}" };
    }
}
