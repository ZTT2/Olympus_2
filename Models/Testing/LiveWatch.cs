using System;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// B4.20, Watch a junior's test live: a senior opens a colleague's test in progress (a Draft test session) read-only; the readings
/// appear as the junior's computer syncs them, and the senior pins comments on readings that the junior sees as they sync. It uses the
/// sync channel that is there (a shorter run interval while a test is watched or shared, <c>SyncScheduler.BeginLive</c>) and the test
/// comments of peer review (<see cref="TestComments"/>); there is no voice or video. Only the accounts that may review a test may watch
/// it, the people who worked on it never watch their own: the sync service checks the same rule on the comments
/// (<c>ReviewWriteCheck.MayCommentOnDraft</c>). A junior's test is seen only once the junior chose Share live (the draft is then saved
/// to the database as the readings change, so it syncs); otherwise it is on the junior's computer only.
/// </summary>
public static class LiveWatch
{
    public const string NotInProgress = "Only a test in progress can be watched live.";
    public const string OwnTest = "This is a test you worked on: you can't watch it as a reviewer.";
    public const string PhysicistsOnly = "Only a physicist or administrator can watch a test live.";

    /// <summary>
    /// Why <paramref name="me"/> may not watch the test session <paramref name="session"/> live, or null when they may: a test in progress,
    /// an account that may edit and is not a trainee, that may approve peer reviews, under Senior reviewers a senior reviewer, and not
    /// one that started, held or is named on the test (<see cref="DraftHandover.WorkedOn"/>).
    /// </summary>
    public static string? Refusal(User? me, TestSession session, ReviewerRule rule)
    {
        if (me is null || !ClientAccess.CanEdit(me) || me.IsTrainee) return PhysicistsOnly;
        if (session.Status != TestSession.Draft || session.Id is not { } id) return NotInProgress;
        if (!Permissions.Has(me, Permission.ReviewTests)) return Permissions.ReviewRefusal;
        if (rule == ReviewerRule.SeniorReviewers && !me.IsSeniorReviewer) return TestReviews.NotSeniorReviewerMessage;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        return DraftHandover.WorkedOn(transaction, id).Contains(me.UserId ?? -1) ? OwnTest : null;
    }

    /// <summary>
    /// Why <paramref name="me"/> may not comment on, pin a comment to or keep a note on test session <paramref name="sessionId"/>, or null
    /// when they may: a test that is not in progress is open to every account that may comment; on a Draft only the people who worked on
    /// it and those who may watch it (<see cref="Refusal"/>). The sync service checks the same (<c>ReviewWriteCheck.MayCommentOnDraft</c>).
    /// </summary>
    public static string? CommentRefusal(User? me, int sessionId)
    {
        var rule = TestReviews.ReadReviewerRule();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var status = Db.Query(transaction, "SELECT Status FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", sessionId)).FirstOrDefault();
        if (status != TestSession.Draft) return null;
        if (me?.UserId is { } own && DraftHandover.WorkedOn(transaction, sessionId).Contains(own)) return null;
        if (me is null || !ClientAccess.CanEdit(me) || me.IsTrainee) return PhysicistsOnly;
        if (!Permissions.Has(me, Permission.ReviewTests)) return Permissions.ReviewRefusal;
        return rule == ReviewerRule.SeniorReviewers && !me.IsSeniorReviewer ? TestReviews.NotSeniorReviewerMessage : null;
    }
}
