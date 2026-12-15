using System;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Peer review on the Test Results tab (D306): Request Review… in Sign's place while a test needs a review, the Review column and
/// status line, and what a supervised trainee may not do (sign, email, mark sent, retest, delete).
/// </summary>
public partial class UnitTestingViewModel
{
    /// <summary>The signed-in account is a trainee (it tests under its supervisor, D306).</summary>
    private static bool IsTraineeUser => GlobalConfig.currentUser is { IsTrainee: true };

    /// <summary>Sign, email, mark sent, retest and delete: staff only, never a trainee (D306).</summary>
    public bool CanManage => CanEdit && !IsTraineeUser;

    /// <summary>The practice's "Peer review before signing" setting, read with the sessions.</summary>
    private PeerReviewRule _reviewRule;

    /// <summary>The practice's reviewer rule "Who reviews" (D326), read with the sessions.</summary>
    private ReviewerRule _reviewerRule;

    private bool ReviewAllowsSigning(TestSession session) =>
        TestReviews.SignBlocker(_reviewRule, session, session.Review ?? ReviewStanding.None) is null;

    /// <summary>A completed, unsigned test that needs a peer review and has none waiting or approved: Request Review… shows in Sign's place.</summary>
    public bool CanRequestReview => CanManage && !IsUnitRetired && SelectedSession is { IsComplete: true, IsSigned: false, HasNewerRules: false } s
                                    && TestReviews.NeedsRequest(_reviewRule, s, s.Review ?? ReviewStanding.None);

    /// <summary>The Sign button shows unless Request Review… takes its place.</summary>
    public bool ShowSign => CanManage && !CanRequestReview;

    /// <summary>Sign's tooltip: what it does, or why the peer review does not let the selected test be signed yet.</summary>
    public string SignTip => SelectedSession is { IsComplete: true, IsSigned: false } s
                             && TestReviews.SignBlocker(_reviewRule, s, s.Review ?? ReviewStanding.None, _reviewerRule) is { } blocker
        ? blocker
        : "Sign the selected completed test. It is then locked: later changes need a reason and are recorded as amendments.";

    /// <summary>The selected test's review under the toolbar: who it waits for, the reviewer's comments, or the approval.</summary>
    public string ReviewText => SelectedSession?.Review?.Latest switch
    {
        { IsRequested: true } r when SelectedSession.Review.ReviewerWorkedOn => $"Peer review: {TestReviews.ReviewerWorkedOnText(r)}",
        { IsRequested: true } r => $"Peer review: waiting for {r.RequestedToName} (asked {r.RequestedDate.ToString("d", CultureInfo.CurrentCulture)}).",
        { IsReturned: true } r => $"Peer review: returned by {r.RequestedToName}: {r.Comment}",
        { IsSelfApproved: true } r => $"Peer review: self-approved by {r.RequestedToName} on {r.When.ToString("d", CultureInfo.CurrentCulture)}"
                                      + (string.IsNullOrWhiteSpace(r.Comment) ? "." : $": {r.Comment}"),
        { IsApproved: true } r when string.IsNullOrWhiteSpace(r.Comment) =>
            $"Peer review: approved by {r.RequestedToName} on {r.When.ToString("d", CultureInfo.CurrentCulture)}.",
        { IsApproved: true } r => $"Peer review: approved by {r.RequestedToName} on {r.When.ToString("d", CultureInfo.CurrentCulture)}: {r.Comment}",
        _ => string.Empty
    };

    public bool HasReviewText => ReviewText.Length > 0;

    /// <summary>The selected test waits for the signed-in account's review: it opens read-only with Approve and Return with Comments.</summary>
    private static bool IsAwaitingMyReview(TestSession? session) =>
        session?.Review is { IsWaiting: true, Latest: { } r } && r.RequestedToId is { } to && to == GlobalConfig.currentUser?.UserId;

    /// <summary>The selected completed, unsigned test waits for a peer review: Review…, Approve… and Return with Comments… show.</summary>
    public bool IsSelectedInReview => SelectedSession is { IsComplete: true, IsSigned: false, Review.IsWaiting: true };

    /// <summary>The signed-in account is the reviewer the selected test waits for: the review actions are turned on.</summary>
    public bool CanDecideSelectedReview => CanEdit && IsSelectedInReview && IsAwaitingMyReview(SelectedSession)
                                           && SelectedSession?.Review?.Latest is { } waiting && MayDecide(waiting, _reviewerRule);

    /// <summary>
    /// The signed-in account, asked for the waiting review, may decide it: not its author, and under Senior reviewers a senior
    /// reviewer (a trainee's review goes to its supervisor whatever the rule).
    /// </summary>
    internal static bool MayDecide(TestReview waiting, ReviewerRule rule) =>
        GlobalConfig.currentUser is { UserId: { } me } user && waiting.RequestedById != me
        && (rule != ReviewerRule.SeniorReviewers || waiting.Supervised || user.IsSeniorReviewer)
        && (waiting.Supervised || Permissions.Has(user, Permission.ReviewTests));

    /// <summary>The review actions' tooltip: what they do, or the rule that keeps the signed-in account from deciding.</summary>
    public string DecideReviewTip => SelectedSession?.Review?.Latest is not { IsRequested: true } waiting
        ? string.Empty
        : CanDecideSelectedReview
            ? "Open the test read-only to tick the reviewer checklist, then Approve or Return with Comments"
            : ReviewBlockedReason(waiting, _reviewerRule);

    /// <summary>
    /// Why the signed-in account may not decide a waiting review (the rules of <see cref="TestReviews"/>), naming the active reviewer
    /// rule "Who reviews" (D326): nobody decides a review they asked for, only the physicist it was asked of decides it, and
    /// under Senior reviewers only a senior reviewer.
    /// </summary>
    internal static string ReviewBlockedReason(TestReview waiting, ReviewerRule rule) => GlobalConfig.currentUser switch
    {
        not { UserId: not null } => "Sign in to review a test.",
        _ when !ClientAccess.CanEdit(GlobalConfig.currentUser) => "Only a physicist reviews a test.",
        { UserId: { } me } when waiting.RequestedById == me && rule == ReviewerRule.SelfApproval =>
            $"Who reviews: Self-approval. You asked {waiting.RequestedToName} to review this test, so only they can approve or return it.",
        { UserId: { } me } when waiting.RequestedById == me =>
            $"Who reviews: {TestReviews.Label(rule)}. {TestReviews.SelfReviewMessage} Only {waiting.RequestedToName}, who was asked, can approve or return it.",
        { UserId: { } me } user when waiting.RequestedToId == me && rule == ReviewerRule.SeniorReviewers && !waiting.Supervised && !user.IsSeniorReviewer =>
            $"{TestReviews.NotSeniorReviewerMessage} You are not marked as one.",
        { UserId: { } me } user when waiting.RequestedToId == me && !waiting.Supervised && !Permissions.Has(user, Permission.ReviewTests) =>
            Permissions.ReviewRefusal,
        _ => $"Who reviews: {TestReviews.Label(rule)}. This review was asked of {waiting.RequestedToName}. Only they can approve or return it."
    };

    /// <summary>Review… (and Approve…, Return with Comments… in the right-click menu): the test opens read-only with the decision.</summary>
    [RelayCommand]
    private void ReviewTest()
    {
        if (!CanDecideSelectedReview) return;
        OpenTest();
    }

    private bool _reviewDialogRegistered;

    /// <summary>Request Review… was opened by a Sign… from another page: approving it myself goes on to Sign Test.</summary>
    private bool _signAfterReview;

    /// <summary>Test seam: the Request Review dialog while it is open.</summary>
    internal RequestReviewViewModel? ReviewRequester { get; private set; }

    /// <summary>Request Review…: pick a physicist (never yourself) to review the selected completed test.</summary>
    [RelayCommand]
    private void RequestReview()
    {
        if (!CanRequestReview || SelectedSession is not { Id: { } id } session) return;
        if (!_reviewDialogRegistered)
        {
            _dialog.Register<RequestReviewView, RequestReviewViewModel>();
            _reviewDialogRegistered = true;
        }

        if (GlobalConfig.currentUser is not { } author) return;
        System.Collections.Generic.List<User> reviewers = new();
        // Who reviews (D326): every other physicist, or only the senior reviewers; the rule is read now, not at load.
        var rule = _reviewerRule;
        var canSelfApprove = false;
        if (Attempt(() =>
                {
                    rule = TestReviews.ReadReviewerRule();
                    reviewers = TestReviews.Reviewers(id, rule, author, UserManager.GetUsers());
                    canSelfApprove = TestReviews.CanSelfApprove(id, author);
                },
                "Could not read the physicists' accounts.") is { } problem)
        {
            _notify("Testing", problem, false);
            return;
        }

        _reviewerRule = rule;
        var requester = new RequestReviewViewModel(_dialog, id, $"{session.TestType}, {session.TestDateDisplay}", reviewers, rule,
            canSelfApprove);
        ReviewRequester = requester;
        _dialog.CreateDialog(requester)
            .WithSuccessCallback(_ =>
            {
                ReviewRequester = null;
                // Approve it myself from a Sign… (the Site Workspace, the Dashboard): Sign Test follows once the test is read again.
                if (requester.ApproveMyself && _signAfterReview)
                {
                    _openSessionId = id;
                    _revealSigns = true;
                }

                _signAfterReview = false;
                Refresh();
                _notify("Testing", requester.ApproveMyself ? "Test self-approved: you can sign it" : $"Review requested from {requester.SelectedReviewer?.DisplayName}", true);
            })
            .WithCancelCallback(() =>
            {
                ReviewRequester = null;
                _signAfterReview = false;
            })
            .Dismissible()
            .Show();
    }

    /// <summary>Gives the testing dialog its review: the author's banner, or Approve and Return with Comments for the reviewer.</summary>
    private void AttachReview(TestSessionEditorViewModel editor, TestSession? session)
    {
        if (session?.Review is not { Latest: { } latest }) return;
        editor.ShowReview(latest, IsAwaitingMyReview(session) && MayDecide(latest, _reviewerRule), _reviewerRule, session.Review.ReviewerWorkedOn);
    }
}
