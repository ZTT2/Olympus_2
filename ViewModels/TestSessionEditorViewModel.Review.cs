using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// Peer review in the testing dialog header (D306): the author sees where the review stands and the reviewer's comments; the
// reviewer, who opens the test read-only, approves it (optional comment) or returns it with comments.
public partial class TestSessionEditorViewModel
{
    /// <summary>The newest review row of the stored session; null when it was never asked for.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReviewNote), nameof(ReviewNote), nameof(IsReviewReturned), nameof(ShowReviewBlocked), nameof(ReviewBlockedReason))]
    private TestReview? _review;

    /// <summary>The signed-in account is the reviewer of a waiting review: Approve and Return with Comments show.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasReviewNote), nameof(ShowReviewBlocked))] private bool _isReviewing;

    /// <summary>The reviewer's comment: optional to approve, required to return.</summary>
    [ObservableProperty] private string? _reviewComment;

    [ObservableProperty] private string? _reviewMessage;

    partial void OnReviewCommentChanged(string? value) => ReviewMessage = null;

    /// <summary>Set by the Test Results tab when it opens the dialog.</summary>
    internal void ShowReview(TestReview latest, bool decide, ReviewerRule rule = ReviewerRule.PeerReview, bool reviewerWorkedOn = false)
    {
        _reviewerRule = rule;
        _reviewerWorkedOn = reviewerWorkedOn;
        Review = latest;
        IsReviewing = decide && latest.IsRequested && _sessionId is not null;
        LoadTestComments();   // TST.15: the comments pinned to the tests
    }

    public bool HasReviewNote => Review is not null && !IsReviewing;

    /// <summary>Returned comments are something the author must not miss: the banner is a warning then.</summary>
    public bool IsReviewReturned => Review is { IsReturned: true };

    /// <summary>The author's banner: who the review waits for, the returned comments, or the approval.</summary>
    public string ReviewNote => Review switch
    {
        { IsRequested: true } r when _reviewerWorkedOn => TestReviews.ReviewerWorkedOnText(r),
        { IsRequested: true } r => $"Waiting for peer review by {r.RequestedToName} (asked {Day(r.RequestedDate)}).",
        { IsReturned: true } r => $"Returned by {r.RequestedToName} on {Day(r.When)}: {r.Comment}",
        { IsSelfApproved: true } r => $"Self-approved by {r.RequestedToName} on {Day(r.When)}" + (string.IsNullOrWhiteSpace(r.Comment) ? "." : $": {r.Comment}"),
        { IsApproved: true } r => $"Approved by {r.RequestedToName} on {Day(r.When)}" + (string.IsNullOrWhiteSpace(r.Comment) ? "." : $": {r.Comment}"),
        _ => string.Empty
    };

    /// <summary>The reviewer's line: who asked, and when.</summary>
    public string ReviewRequestText => Review is { } r
        ? $"{r.RequestedByName}{(r.Supervised ? " (trainee)" : string.Empty)} asked you to review this test on {Day(r.RequestedDate)}."
        : string.Empty;

    private static string Day(DateTime date) => date.ToString("d", CultureInfo.CurrentCulture);

    /// <summary>
    /// A review waits, but not for the signed-in account: Approve and Return with Comments show turned off in the banner, with
    /// <see cref="ReviewBlockedReason"/> as their tooltip.
    /// </summary>
    public bool ShowReviewBlocked => Review is { IsRequested: true } && !_reviewerWorkedOn && !IsReviewing && _sessionId is not null;

    /// <summary>The rule that keeps the signed-in account from deciding the waiting review.</summary>
    public string ReviewBlockedReason => Review is { IsRequested: true } waiting ? UnitTestingViewModel.ReviewBlockedReason(waiting, _reviewerRule) : string.Empty;

    /// <summary>The practice's reviewer rule "Who reviews" (D326) when the Test Results tab opened the dialog.</summary>
    private ReviewerRule _reviewerRule;

    /// <summary>The account asked has worked on the test since (<see cref="ReviewStanding.ReviewerWorkedOn"/>): nobody decides this request.</summary>
    private bool _reviewerWorkedOn;

    /// <summary>Approve's tooltip: what it does, or the reviewer checklist it waits for (TST.15).</summary>
    public string ApproveReviewTip => ReviewChecklistDone
        ? "Approve this version of the test: its author can then sign it. A later change needs a new review."
        : "Tick each check of the reviewer checklist first. Approve waits for them.";

    /// <summary>Raised after Approve or Return with the toast text (the Test Results tab reloads).</summary>
    public event Action<string>? Reviewed;

    [RelayCommand(CanExecute = nameof(ReviewChecklistDone))]
    private void ApproveReview() => Decide(approve: true);

    [RelayCommand]
    private void ReturnReview() => Decide(approve: false);

    private void Decide(bool approve)
    {
        if (!IsReviewing || _sessionId is not { } id) return;
        ReviewMessage = null;
        if (!approve && string.IsNullOrWhiteSpace(ReviewComment))
        {
            ReviewMessage = TestReviews.ReturnNeedsCommentMessage;
            return;
        }

        var comment = ReviewComment;
        if (Attempt(() =>
            {
                if (approve) TestReviews.Approve(id, comment, DateTime.Now);
                else TestReviews.Return(id, comment!, DateTime.Now);
            }, approve ? "Could not approve the test." : "Could not return the test.") is { } problem)
        {
            ReviewMessage = problem;
            return;
        }

        IsReviewing = false;
        Reviewed?.Invoke(approve ? "Test approved: the author can sign it" : "Test returned to the author with your comments");
        FinishClosing();
        CloseDialog(saved: false);
    }
}
