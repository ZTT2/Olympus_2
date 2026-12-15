using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Records;

namespace Olympus_2.Models.Testing;

/// <summary>A draft that was handed over: what Undo needs to give it back.</summary>
public sealed record HandedOverDraft(int SessionId, string From, string To, long CommentId, string Modified);

/// <summary>
/// Hands a Draft test session to a colleague with a note (Q69): the session's <c>Physicist</c>, which says whose draft it is
/// (<see cref="OpenDrafts"/>), becomes the colleague, so it leaves one list and enters the other. The account that started the test
/// (<c>CreatedByUserID</c>) and every reading stay as they are. A completed or signed test and a trainee's are never handed over. The note is a comment on
/// the test that names the colleague, so the notification centre tells them; the audit trail names both people.
/// </summary>
public static class DraftHandover
{
    public const string AuditField = "Handed over";
    public const string NotDraft = "Only a draft can be handed over. This test is completed or signed.";
    public const string NotHolder = "You can hand over only your own drafts. An administrator can hand over a colleague's.";

    public const string TraineeDraft = "A trainee started this test, so it stays with the trainee and goes to their supervisor for review.";

    /// <summary>Why <paramref name="actor"/> can't hand this test session over, or null. Reads the database for a draft the account holds.</summary>
    public static string? Problem(TestSession? session, User? actor) =>
        session is null ? "That test no longer exists."
        : !ClientAccess.CanEdit(actor) ? "You can't change tests."
        : !IsDraft(session.Status, session.IsSigned) ? NotDraft
        : !IsHolder(session.Physicist, actor!) ? NotHolder
        : session.Id is { } id && IsTraineesDraft(id) ? TraineeDraft
        : null;

    /// <summary>A trainee started this test: its draft is not handed over.</summary>
    public static bool IsTraineesDraft(int sessionId)
    {
        using var connection = Db.Open();
        return Db.ScalarLong(connection, "SELECT COUNT(*) FROM TestSessions s JOIN Users u ON u.ID = s.CreatedByUserID WHERE s.ID = $id AND u.AccessLevel = $trainee",
            ("$id", sessionId), ("$trainee", AccessLevels.Trainee)) > 0;
    }

    private static bool IsDraft(string? status, bool signed) => status == TestSession.Draft && !signed;

    private static bool IsHolder(string? physicist, User actor) =>
        actor.IsAdministrator || string.Equals(physicist?.Trim(), actor.DisplayName.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Hands the draft over, in one transaction with its comment and audit entry.</summary>
    public static HandedOverDraft HandOver(int sessionId, int toUserId, string? note, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var stored = Read(transaction, sessionId);
        if (!IsDraft(stored.Status, stored.Signed)) throw new InvalidOperationException(NotDraft);
        if (!IsHolder(stored.Physicist, actor)) throw new UnauthorizedAccessException(NotHolder);
        if (TestReviews.IsTraineeAccount(transaction, TestManager.CreatorOf(transaction, sessionId))) throw new InvalidOperationException(TraineeDraft);
        var to = Db.Query(transaction, "SELECT FirstName, LastName, Username FROM Users WHERE ID = $id AND (AccessLevel IS NULL OR AccessLevel < 2) AND SuspendedDate IS NULL",
                     r => ClientWrites.DisplayName(r.Str(0), r.Str(1), r.Str(2)), ("$id", toUserId)).FirstOrDefault()
                 ?? throw new InvalidOperationException("Choose a colleague with a staff account.");
        var from = stored.Physicist.TextOr("(nobody)").Trim();
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException($"{to} has this draft already.");
        // Everyone who held the draft, before its name changes: none of them reviews it (D306).
        AddHolders(transaction, sessionId, AccountsNamed(transaction, from).Append(AccountUid(transaction, toUserId)));
        var modified = Write(transaction, sessionId, to);
        AuditTrail.Record(transaction, "TestSession", Key(sessionId), AuditTrail.Changed, AuditField, from, to);
        var text = $"@{to} {from} handed this draft over to you." + (note.NullIfBlank() is { } n ? $" {n}" : string.Empty);
        var comment = RecordComments.Add(transaction, "TestSession", sessionId, CommentKind.Comment, text, actor);
        transaction.Commit();
        return new HandedOverDraft(sessionId, from, to, comment.Id, modified);
    }

    /// <summary>Undo: gives the draft back when nobody has saved it since. Refused when the colleague worked on it or signed it.</summary>
    public static void TakeBack(HandedOverDraft handed, User actor)
    {
        ClientAccess.EnsureCanEdit(actor);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var stored = Read(transaction, handed.SessionId);
        if (!IsDraft(stored.Status, stored.Signed) || stored.Physicist != handed.To || stored.Modified != handed.Modified)
            throw new InvalidOperationException($"{handed.To} has worked on this test since. Ask them to hand it back.");
        Write(transaction, handed.SessionId, handed.From);
        AuditTrail.Record(transaction, "TestSession", Key(handed.SessionId), AuditTrail.Changed, AuditField, handed.To, handed.From);
        Db.Execute(transaction, "DELETE FROM RecordComments WHERE ID = $id AND UserID = $u", ("$id", handed.CommentId), ("$u", actor.UserId));
        transaction.Commit();
    }

    /// <summary>The Uids of the accounts whose display name is one of <paramref name="names"/> (the name on a test is text).</summary>
    internal static List<string?> AccountsNamed(Microsoft.Data.Sqlite.SqliteTransaction transaction, params string?[] names) =>
        Db.Query(transaction, "SELECT FirstName, LastName, Username, Uid FROM Users",
                r => (Name: ClientWrites.DisplayName(r.Str(0), r.Str(1), r.Str(2)), Uid: r.Str(3)))
            .Where(u => names.Any(n => DraftHolders.SameName(n, u.Name))).Select(u => u.Uid).ToList();

    private static string? AccountUid(Microsoft.Data.Sqlite.SqliteTransaction transaction, int userId) =>
        Db.Query(transaction, "SELECT Uid FROM Users WHERE ID = $id", r => r.Str(0), ("$id", userId)).FirstOrDefault();

    /// <summary>Adds accounts to the session's holders (<see cref="DraftHolders"/>); none is ever taken off, Undo included.</summary>
    internal static void AddHolders(Microsoft.Data.Sqlite.SqliteTransaction transaction, int sessionId, IEnumerable<string?> uids)
    {
        var stored = HoldersOf(transaction, sessionId);
        var all = DraftHolders.With(stored, uids);
        if (all != stored)
            Db.Execute(transaction, $"UPDATE TestSessions SET {DraftHolders.Column} = $h WHERE ID = $id", ("$h", all), ("$id", sessionId));
    }

    private static string? HoldersOf(Microsoft.Data.Sqlite.SqliteTransaction transaction, int sessionId) =>
        Db.Query(transaction, $"SELECT {DraftHolders.Column} FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", sessionId)).FirstOrDefault();

    /// <summary>
    /// The accounts that are not independent of the test, so they never review it (D306): the one that started it, everyone who held
    /// its draft and the one named on it now. The sync service checks the same (<see cref="ReviewFacts.WorkedOn"/>).
    /// </summary>
    internal static HashSet<int> WorkedOn(Microsoft.Data.Sqlite.SqliteTransaction transaction, int sessionId)
    {
        var holders = DraftHolders.Parse(HoldersOf(transaction, sessionId));
        var name = Read(transaction, sessionId).Physicist;
        var ids = Db.Query(transaction, "SELECT ID, Uid, FirstName, LastName, Username FROM Users",
                r => (Id: r.GetInt32(0), Uid: r.Str(1), Name: ClientWrites.DisplayName(r.Str(2), r.Str(3), r.Str(4))))
            .Where(u => holders.Contains(u.Uid, StringComparer.Ordinal) || DraftHolders.SameName(name, u.Name)).Select(u => u.Id).ToHashSet();
        if (TestManager.CreatorOf(transaction, sessionId) is { } creator) ids.Add(creator);
        return ids;
    }

    private sealed record Stored(string? Physicist, string? Status, bool Signed, string? Modified);

    private static Stored Read(Microsoft.Data.Sqlite.SqliteTransaction transaction, int sessionId) =>
        Db.Query(transaction, "SELECT Physicist, Status, SignedDate, ModifiedDate FROM TestSessions WHERE ID = $id",
            r => new Stored(r.Str(0), r.Str(1), r.Str(2) is { Length: > 0 }, r.Str(3)), ("$id", sessionId)).FirstOrDefault()
        ?? throw new InvalidOperationException("That test no longer exists.");

    private static string Write(Microsoft.Data.Sqlite.SqliteTransaction transaction, int sessionId, string physicist)
    {
        Db.Execute(transaction, "UPDATE TestSessions SET Physicist = $p, ModifiedDate = $m WHERE ID = $id AND Status = $draft AND SignedDate IS NULL",
            ("$p", physicist), ("$m", DateTime.UtcNow), ("$id", sessionId), ("$draft", TestSession.Draft));
        return Read(transaction, sessionId).Modified ?? string.Empty;
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
