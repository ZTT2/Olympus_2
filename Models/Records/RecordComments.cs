using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Records;

/// <summary>What a record comment is: a comment in the thread, a pinned note shown first, or a private note only its author sees.</summary>
public enum CommentKind
{
    Comment,
    Pinned,
    Private
}

/// <summary>One comment on a record (shared block #2).</summary>
public sealed record RecordComment(long Id, string Entity, int EntityId, CommentKind Kind, int? AuthorId, string AuthorName,
    DateTime CreatedAt, string Body)
{
    /// <summary>"Dana Lee · 12 Dec 14:05".</summary>
    public string Byline => $"{AuthorName} · {CreatedAt.ToString("d MMM HH:mm", CultureInfo.CurrentCulture)}";

    public bool IsPinned => Kind == CommentKind.Pinned;
    public bool IsPrivate => Kind == CommentKind.Private;
}

/// <summary>
/// A comment thread with @mentions on any record (shared block #2; the Boards task sheet is the first user). A record is named
/// the way the audit trail names it (entity name and row ID, with the row's Uid so the comment syncs). A mention is
/// "@Display Name" in the text; it is found again when the comments are read, so no list of mentioned accounts is stored.
/// Comments are staff only; a private note is shown only to its author.
/// </summary>
public static class RecordComments
{
    public const string Table = "RecordComments";

    /// <summary>The longest comment kept.</summary>
    public const int MaxLength = 4000;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS RecordComments (
                                   ID INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Entity TEXT NOT NULL,
                                   EntityID TEXT NOT NULL,
                                   EntityUid TEXT,
                                   Kind TEXT NOT NULL DEFAULT 'Comment',
                                   UserID INTEGER,
                                   CreatedAt TEXT NOT NULL,
                                   Body TEXT NOT NULL
                               )
                               """);
        Db.Execute(connection, "CREATE INDEX IF NOT EXISTS IX_RecordComments_Entity ON RecordComments(Entity, EntityID)");
    }

    /// <summary>The comments of one record that <paramref name="viewerId"/> may see: pinned notes first, then oldest first.</summary>
    public static List<RecordComment> Get(string entity, int id, int? viewerId) =>
        Db.Query($"""
                  {Select}
                  WHERE c.Entity = $e AND c.EntityID = $id AND (c.Kind <> 'Private' OR c.UserID = $viewer)
                  ORDER BY CASE c.Kind WHEN 'Pinned' THEN 0 ELSE 1 END, c.CreatedAt, c.ID
                  """, Read, ("$e", entity), ("$id", id.ToString(CultureInfo.InvariantCulture)), ("$viewer", viewerId));

    /// <summary>
    /// The pinned notes of several records of one kind, newest first (a site's units' notes in one read, SWS.03); none while the
    /// table does not exist yet.
    /// </summary>
    public static List<RecordComment> Pinned(string entity, IReadOnlyCollection<int> ids)
    {
        if (ids.Count == 0) return new List<RecordComment>();
        using (var connection = Db.Open())
            if (!Db.TableExists(connection, Table)) return new List<RecordComment>();
        var wanted = ids.Select(i => i.ToString(CultureInfo.InvariantCulture)).ToHashSet(StringComparer.Ordinal);
        return Db.Query($"""
                         {Select}
                         WHERE c.Entity = $e AND c.Kind = 'Pinned'
                         ORDER BY c.CreatedAt DESC, c.ID DESC
                         """, Read, ("$e", entity))
            .Where(c => wanted.Contains(c.EntityId.ToString(CultureInfo.InvariantCulture))).ToList();
    }

    /// <summary>
    /// Adds a comment by <paramref name="author"/> and returns it. Refused for a client account and for an empty text; the text
    /// is cut at <see cref="MaxLength"/>.
    /// </summary>
    public static RecordComment Add(string entity, int id, CommentKind kind, string body, User author)
    {
        if (!CanComment(author, entity, kind)) throw new UnauthorizedAccessException("Client accounts can't add comments.");
        EnsureMayCommentOnTest(author, entity, id);
        var text = (body ?? string.Empty).Trim();
        if (text.Length == 0) throw new InvalidOperationException("Write a comment first.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var added = Add(transaction, entity, id, kind, text, author);
        transaction.Commit();
        return added;
    }

    /// <summary>Adds a comment inside the caller's transaction (a draft handed over with its note, Q69); the caller checked the account and the text.</summary>
    internal static RecordComment Add(SqliteTransaction transaction, string entity, int id, CommentKind kind, string text, User author)
    {
        if (text.Length > MaxLength) text = text[..MaxLength];
        var now = DateTime.Now;
        var newId = Db.Insert(transaction, $"""
                                            INSERT INTO RecordComments (Entity, EntityID, EntityUid, Kind, UserID, CreatedAt, Body)
                                            VALUES ($e, $id, {RecordUid.Sql(transaction, entity)}, $kind, $user, $at, $body)
                                            """,
            ("$e", entity), ("$id", id.ToString(CultureInfo.InvariantCulture)), ("$kind", kind.ToString()), ("$user", author.UserId),
            ("$at", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)), ("$body", text));
        return new RecordComment(newId, entity, id, kind, author.UserId, author.DisplayName, now, text);
    }

    /// <summary>
    /// The entities a trainee account may comment on and keep private notes about (its own rows only; never a pinned note): the
    /// education records it reads (the CBT library, CBT.07 and CBT.11).
    /// </summary>
    public static IReadOnlySet<string> TraineeEntities { get; } = new HashSet<string>(StringComparer.Ordinal) { "CbtNode" };

    /// <summary>Staff comment on any record; a trainee adds comments and private notes on <see cref="TraineeEntities"/>; clients never.</summary>
    public static bool CanComment(User? user, string entity, CommentKind kind) =>
        ClientAccess.CanEdit(user) || (user is { IsTrainee: true } && kind != CommentKind.Pinned && TraineeEntities.Contains(entity));

    /// <summary>
    /// B4.20: a test in progress (a Draft test session) takes comments, pins and notes only from the people who worked on it and those who
    /// may review it (<see cref="LiveWatch.CommentRefusal"/>), as the sync service checks.
    /// </summary>
    private static void EnsureMayCommentOnTest(User author, string entity, int id)
    {
        if (entity == TestComments.Entity && LiveWatch.CommentRefusal(author, id) is { } refusal) throw new UnauthorizedAccessException(refusal);
    }

    /// <summary>
    /// Sets <paramref name="author"/>'s one private note on a record (a personal note, CBT.07): replaces the note there was, and an
    /// empty text removes it. Returns the note, or null when removed.
    /// </summary>
    public static RecordComment? SetPrivateNote(string entity, int id, string? body, User author)
    {
        if (!CanComment(author, entity, CommentKind.Private)) throw new UnauthorizedAccessException("Client accounts can't keep notes.");
        EnsureMayCommentOnTest(author, entity, id);
        var text = (body ?? string.Empty).Trim();
        if (text.Length > MaxLength) text = text[..MaxLength];
        var now = DateTime.Now;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = Db.Query(transaction, "SELECT ID FROM RecordComments WHERE Entity = $e AND EntityID = $id AND Kind = 'Private' AND UserID = $user ORDER BY ID",
            r => r.GetInt64(0), ("$e", entity), ("$id", id.ToString(CultureInfo.InvariantCulture)), ("$user", author.UserId));
        RecordComment? result = null;
        if (text.Length == 0)
            Db.Execute(transaction, "DELETE FROM RecordComments WHERE Entity = $e AND EntityID = $id AND Kind = 'Private' AND UserID = $user",
                ("$e", entity), ("$id", id.ToString(CultureInfo.InvariantCulture)), ("$user", author.UserId));
        else if (existing.Count > 0)
        {
            // One note per author and record: the first row keeps the text, any other (two computers before a sync) goes.
            Db.Execute(transaction, "UPDATE RecordComments SET Body = $body, CreatedAt = $at WHERE ID = $id",
                ("$body", text), ("$at", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)), ("$id", existing[0]));
            foreach (var extra in existing.Skip(1)) Db.Execute(transaction, "DELETE FROM RecordComments WHERE ID = $id", ("$id", extra));
            result = new RecordComment(existing[0], entity, id, CommentKind.Private, author.UserId, author.DisplayName, now, text);
        }
        else
        {
            var newId = Db.Insert(transaction, $"""
                                                INSERT INTO RecordComments (Entity, EntityID, EntityUid, Kind, UserID, CreatedAt, Body)
                                                VALUES ($e, $id, {RecordUid.Sql(transaction, entity)}, 'Private', $user, $at, $body)
                                                """,
                ("$e", entity), ("$id", id.ToString(CultureInfo.InvariantCulture)), ("$user", author.UserId),
                ("$at", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)), ("$body", text));
            result = new RecordComment(newId, entity, id, CommentKind.Private, author.UserId, author.DisplayName, now, text);
        }
        transaction.Commit();
        return result;
    }

    /// <summary>The private notes <paramref name="userId"/> keeps on records of <paramref name="entity"/>, by record ID (one read per page load).</summary>
    public static Dictionary<int, string> PrivateNotesOf(string entity, int userId)
    {
        var notes = new Dictionary<int, string>();
        foreach (var (key, body) in Db.Query("SELECT EntityID, Body FROM RecordComments WHERE Entity = $e AND Kind = 'Private' AND UserID = $user ORDER BY ID",
                     r => (r.GetString(0), r.Str(1) ?? string.Empty), ("$e", entity), ("$user", userId)))
            if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) notes.TryAdd(id, body);
        return notes;
    }

    /// <summary>Every shared comment (not private notes) on records of <paramref name="entity"/>, oldest first (one read per page load).</summary>
    public static List<RecordComment> ThreadsOf(string entity) =>
        Db.Query($"""
                  {Select}
                  WHERE c.Entity = $e AND c.Kind <> 'Private'
                  ORDER BY c.CreatedAt, c.ID
                  """, Read, ("$e", entity));

    /// <summary>How many comments (not private notes) each record of <paramref name="entity"/> has, by record ID.</summary>
    public static Dictionary<int, int> CountsOf(string entity)
    {
        var counts = new Dictionary<int, int>();
        foreach (var (key, count) in Db.Query("SELECT EntityID, COUNT(*) FROM RecordComments WHERE Entity = $e AND Kind <> 'Private' GROUP BY EntityID",
                     r => (r.GetString(0), r.GetInt32(1)), ("$e", entity)))
            if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) counts[id] = count;
        return counts;
    }

    /// <summary>
    /// The comments since <paramref name="since"/> that answer <paramref name="user"/>: written by someone else, not private, on a
    /// record of <paramref name="entity"/> where the user wrote a comment before them (an answer to a question; CBT.11).
    /// </summary>
    public static List<RecordComment> AnswersTo(User user, string entity, DateTime since)
    {
        using (var connection = Db.Open())
            if (!Db.TableExists(connection, Table)) return new List<RecordComment>();
        return Db.Query($"""
                         {Select}
                         WHERE c.Entity = $e AND c.Kind <> 'Private' AND (c.UserID IS NULL OR c.UserID <> $me) AND c.CreatedAt >= $since
                           AND EXISTS (SELECT 1 FROM RecordComments q WHERE q.Entity = c.Entity AND q.EntityID = c.EntityID AND q.UserID = $me
                                       AND q.Kind <> 'Private' AND (q.CreatedAt < c.CreatedAt OR (q.CreatedAt = c.CreatedAt AND q.ID < c.ID)))
                         ORDER BY c.CreatedAt DESC LIMIT 50
                         """, Read, ("$e", entity), ("$me", user.UserId), ("$since", since.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
    }

    /// <summary>Deletes a comment; only its author or an administrator may.</summary>
    public static void Delete(long commentId, User actor)
    {
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var author = Db.Query(transaction, "SELECT UserID FROM RecordComments WHERE ID = $id", r => r.Int(0), ("$id", commentId));
        if (author.Count == 0) return;
        if (!actor.IsAdministrator && author[0] != actor.UserId) throw new UnauthorizedAccessException("Only the author or an administrator can delete a comment.");
        Db.Execute(transaction, "DELETE FROM RecordComments WHERE ID = $id", ("$id", commentId));
        transaction.Commit();
    }

    /// <summary>Removes every comment of a record, inside the caller's transaction (when the record is deleted).</summary>
    public static void DeleteAll(SqliteTransaction transaction, string entity, int id) =>
        Db.Execute(transaction, "DELETE FROM RecordComments WHERE Entity = $e AND EntityID = $id",
            ("$e", entity), ("$id", id.ToString(CultureInfo.InvariantCulture)));

    /// <summary>
    /// The comments since <paramref name="since"/> that mention <paramref name="user"/> (by "@" and their display name), written by
    /// someone else and not private: the mention notices.
    /// </summary>
    public static List<RecordComment> MentionsOf(User user, DateTime since)
    {
        var name = user.DisplayName;
        if (string.IsNullOrWhiteSpace(name)) return new List<RecordComment>();
        using (var connection = Db.Open())
            if (!Db.TableExists(connection, Table)) return new List<RecordComment>();
        return Db.Query($"""
                         {Select}
                         WHERE c.Kind <> 'Private' AND (c.UserID IS NULL OR c.UserID <> $me) AND c.CreatedAt >= $since
                           AND instr(lower(c.Body), lower($mention)) > 0
                         ORDER BY c.CreatedAt DESC LIMIT 50
                         """, Read, ("$me", user.UserId), ("$since", since.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                ("$mention", "@" + name))
            .Where(c => Mentions(c.Body, name)).ToList();
    }

    /// <summary>True when <paramref name="body"/> mentions <paramref name="displayName"/> ("@Dana Lee", not "@Dana Leeds").</summary>
    public static bool Mentions(string body, string displayName) =>
        !string.IsNullOrWhiteSpace(displayName) &&
        Regex.IsMatch(body ?? string.Empty, "@" + Regex.Escape(displayName.Trim()) + @"(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(200));

    /// <summary>The names of <paramref name="people"/> that <paramref name="body"/> mentions.</summary>
    public static List<string> MentionedNames(string body, IEnumerable<string> people) =>
        people.Where(p => Mentions(body, p)).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>
    /// The text after the last "@" before <paramref name="caret"/>, when the user is typing a mention ("@Da" gives "Da"); null when not.
    /// </summary>
    public static string? MentionPrefix(string text, int caret)
    {
        if (string.IsNullOrEmpty(text)) return null;
        caret = Math.Clamp(caret, 0, text.Length);
        var at = text.LastIndexOf('@', Math.Max(0, caret - 1));
        if (at < 0 || (at > 0 && !char.IsWhiteSpace(text[at - 1]))) return null;
        var prefix = text[(at + 1)..caret];
        return prefix.Contains('\n') || prefix.Length > 30 ? null : prefix;
    }

    private const string Select = """
                                  SELECT c.ID, c.Entity, c.EntityID, c.Kind, c.UserID,
                                         COALESCE(NULLIF(TRIM(COALESCE(u.FirstName, '') || ' ' || COALESCE(u.LastName, '')), ''), u.Username, 'Deleted account'),
                                         c.CreatedAt, c.Body
                                  FROM RecordComments c LEFT JOIN Users u ON u.ID = c.UserID
                                  """;

    private static RecordComment Read(SqliteDataReader r) =>
        new(r.GetInt64(0), r.GetString(1), int.TryParse(r.GetString(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0,
            Enum.TryParse<CommentKind>(r.Str(3), out var kind) ? kind : CommentKind.Comment, r.Int(4), r.Str(5) ?? string.Empty,
            DateTime.TryParse(r.Str(6), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : DateTime.MinValue, r.Str(7) ?? string.Empty);
}
