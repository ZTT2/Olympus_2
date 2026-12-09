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

    private bool ReviewAllowsSigning(TestSession session) =>
        TestReviews.SignBlocker(_reviewRule, session, session.Review ?? ReviewStanding.None) is null;

    /// <summary>A completed, unsigned test that needs a peer review and has none waiting or approved: Request Review… shows in Sign's place.</summary>
    public bool CanRequestReview => CanManage && !IsUnitRetired && SelectedSession is { IsComplete: true, IsSigned: false, HasNewerRules: false } s
                                    && TestReviews.NeedsRequest(_reviewRule, s, s.Review ?? ReviewStanding.None);

    /// <summary>The Sign button shows unless Request Review… takes its place.</summary>
    public bool ShowSign => CanManage && !CanRequestReview;

    /// <summary>Sign's tooltip: what it does, or why the peer review does not let the selected test be signed yet.</summary>
    public string SignTip => SelectedSession is { IsComplete: true, IsSigned: false } s
                             && TestReviews.SignBlocker(_reviewRule, s, s.Review ?? ReviewStanding.None) is { } blocker
        ? blocker
        : "Sign the selected completed test. It is then locked: later changes need a reason and are recorded as amendments.";

    /// <summary>The selected test's review under the toolbar: who it waits for, the reviewer's comments, or the approval.</summary>
    public string ReviewText => SelectedSession?.Review?.Latest switch
    {
        { IsRequested: true } r => $"Peer review: waiting for {r.RequestedToName} (asked {r.RequestedDate.ToString("d", CultureInfo.CurrentCulture)}).",
        { IsReturned: true } r => $"Peer review: returned by {r.RequestedToName}: {r.Comment}",
        { IsApproved: true } r when string.IsNullOrWhiteSpace(r.Comment) =>
            $"Peer review: approved by {r.RequestedToName} on {r.When.ToString("d", CultureInfo.CurrentCulture)}.",
        { IsApproved: true } r => $"Peer review: approved by {r.RequestedToName} on {r.When.ToString("d", CultureInfo.CurrentCulture)}: {r.Comment}",
        _ => string.Empty
    };

    public bool HasReviewText => ReviewText.Length > 0;

    /// <summary>The selected test waits for the signed-in account's review: it opens read-only with Approve and Return with Comments.</summary>
    private static bool IsAwaitingMyReview(TestSession? session) =>
        session?.Review?.Latest is { IsRequested: true } r && r.RequestedToId is { } to && to == GlobalConfig.currentUser?.UserId;

    private bool _reviewDialogRegistered;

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

        var me = GlobalConfig.currentUser?.UserId;
        System.Collections.Generic.List<User> reviewers = new();
        if (Attempt(() => reviewers = UserManager.GetUsers().Where(u => u.CanUsePhysicistApplications && u.UserId != me).ToList(),
                "Could not read the physicists' accounts.") is { } problem)
        {
            _notify("Testing", problem, false);
            return;
        }

        var requester = new RequestReviewViewModel(_dialog, id, $"{session.TestType}, {session.TestDateDisplay}", reviewers);
        ReviewRequester = requester;
        _dialog.CreateDialog(requester)
            .WithSuccessCallback(_ =>
            {
                ReviewRequester = null;
                Refresh();
                _notify("Testing", $"Review requested from {requester.SelectedReviewer?.DisplayName}", true);
            })
            .WithCancelCallback(() => ReviewRequester = null)
            .Dismissible()
            .Show();
    }

    /// <summary>Gives the testing dialog its review: the author's banner, or Approve and Return with Comments for the reviewer.</summary>
    private static void AttachReview(TestSessionEditorViewModel editor, TestSession? session)
    {
        if (session?.Review is not { Latest: { } latest }) return;
        editor.ShowReview(latest, IsAwaitingMyReview(session));
    }
}
