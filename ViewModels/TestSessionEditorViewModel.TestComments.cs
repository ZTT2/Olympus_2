using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Records;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// TST.15: comments pinned to a test in the peer review mode. The reviewer writes them on the test cards; the author reads (and
/// answers) them on the same cards when the test comes back. They are record comments on the saved session (<see cref="TestComments"/>),
/// so @mentions give the usual mention notice.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>
    /// A comment can be pinned to a test now: the session is saved, a review was asked for (the reviewer deciding it, or the author
    /// reading it), and the account may comment.
    /// </summary>
    public bool CanPinTestComments => _sessionId is not null && (IsReviewing || Review is not null || IsWatching) &&
                                      RecordComments.CanComment(GlobalConfig.currentUser, TestComments.Entity, CommentKind.Comment);

    /// <summary>Reads the comments pinned to the session's tests onto their cards (when the review is shown).</summary>
    internal void LoadTestComments()
    {
        if (_sessionId is not { } id) return;
        System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<RecordComment>>? byTest = null;
        if (Attempt(() => byTest = TestComments.ForSession(id, GlobalConfig.currentUser?.UserId), "Could not load the comments on the tests.") is not null)
            return;
        foreach (var test in Tests)
            test.ShowComments(byTest!.TryGetValue(test.Definition.Id, out var list) ? list : Enumerable.Empty<RecordComment>());
        RefreshTestCommentAccess();
    }

    /// <summary>The cards show or hide their Add Comment box (the review state changed).</summary>
    internal void RefreshTestCommentAccess()
    {
        OnPropertyChanged(nameof(CanPinTestComments));
        foreach (var test in Tests) test.RefreshCommentAccess();
    }

    /// <summary>Pins <paramref name="text"/> to <paramref name="test"/>; returns the problem, or null when it was added.</summary>
    internal string? AddTestComment(TestEntryViewModel test, string text)
    {
        if (!CanPinTestComments || _sessionId is not { } id || GlobalConfig.currentUser is not { } me) return "Comments can be added during a peer review.";
        RecordComment? added = null;
        var problem = Attempt(() => added = TestComments.Add(id, test.Definition.Id, text, me), "Could not add the comment.");
        if (added is not null) test.CommentAdded(added);
        return problem;
    }

    /// <summary>A card's comments changed: the count of tests to look at follows.</summary>
    internal void ReviewCommentsChanged()
    {
        OnPropertyChanged(nameof(ReviewFocusText));
        foreach (var test in Tests) test.RefreshReviewFocus();
    }

    /// <summary>Deletes a comment (its author or an administrator); returns the problem, or null.</summary>
    internal string? DeleteTestComment(TestEntryViewModel test, RecordComment comment)
    {
        if (GlobalConfig.currentUser is not { } me) return null;
        var problem = Attempt(() => RecordComments.Delete(comment.Id, me), "Could not delete the comment.");
        if (problem is null) test.CommentDeleted(comment);
        return problem;
    }
}
