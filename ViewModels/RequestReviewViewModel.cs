using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Request Review… (D306): pick the physicist who reviews a completed test before it is signed (never yourself). The reviewer rule
/// "Who reviews" (D-NEW-REVIEW) decides who is offered: every other physicist, only the senior reviewers, or, under Self-approval,
/// also Approve it myself.
/// </summary>
public partial class RequestReviewViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _sessionId;

    public RequestReviewViewModel(DialogManager dialog, int sessionId, string summary, IReadOnlyList<User> reviewers,
        ReviewerRule rule = ReviewerRule.PeerReview, bool canSelfApprove = false)
    {
        _dialog = dialog;
        _sessionId = sessionId;
        Summary = summary;
        Rule = rule;
        CanSelfApprove = canSelfApprove;
        Reviewers = reviewers.OrderBy(u => u.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        _selectedReviewer = Reviewers.Count == 1 ? Reviewers[0] : null;
        _approveMyself = canSelfApprove && Reviewers.Count == 0;   // a solo practice: nobody else to ask
    }

    /// <summary>The test: "Annual survey, 12/1/2026".</summary>
    public string Summary { get; }

    /// <summary>The practice's reviewer rule when the dialog opened.</summary>
    public ReviewerRule Rule { get; }

    /// <summary>Who reviews, as the dialog's lead names it.</summary>
    public string Lead => Rule switch
    {
        ReviewerRule.SelfApproval => "Who reviews: Self-approval. Approve this test yourself, or ask another physicist to approve it or return it with comments.",
        ReviewerRule.SeniorReviewers => "Who reviews: Senior reviewers. A senior reviewer checks this test before it is signed. They approve it, or return it with comments.",
        _ => "Another physicist checks this test before it is signed. They approve it, or return it with comments."
    };

    /// <summary>The accounts that may be asked: every other physicist, or only the senior reviewers under Senior reviewers.</summary>
    public IReadOnlyList<User> Reviewers { get; }

    public bool HasNoReviewers => Reviewers.Count == 0;

    /// <summary>Why nobody is offered, naming the rule (D-NEW-REVIEW): no silent block when the author is the only senior reviewer.</summary>
    public string NoReviewersText => Rule switch
    {
        ReviewerRule.SeniorReviewers => TestReviews.NoOtherSeniorReviewerMessage,
        ReviewerRule.SelfApproval => "There is no other physicist account to ask. Approve the test yourself.",
        _ => "There is no other physicist account to ask. An administrator adds accounts on the Admin page, or sets Who reviews to Self-approval."
    };

    /// <summary>Under Self-approval, for a test that is not a trainee's: "Approve it myself" shows.</summary>
    public bool CanSelfApprove { get; }

    /// <summary>Approve it myself: the author approves its own test (Self-approved) instead of asking a reviewer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrimaryText), nameof(PrimaryIcon), nameof(AsksReviewer))]
    private bool _approveMyself;

    /// <summary>The reviewer list is used (Approve it myself is not ticked).</summary>
    public bool AsksReviewer => !ApproveMyself;

    public string PrimaryText => ApproveMyself ? "Approve" : "Request Review";

    public LucideIconKind PrimaryIcon => ApproveMyself ? LucideIconKind.Check : LucideIconKind.Send;

    /// <summary>The optional comment of a self-approval.</summary>
    [ObservableProperty] private string? _comment;

    [ObservableProperty] private User? _selectedReviewer;
    [ObservableProperty] private string? _validationMessage;

    partial void OnSelectedReviewerChanged(User? value) => ValidationMessage = null;

    partial void OnApproveMyselfChanged(bool value) => ValidationMessage = null;

    [RelayCommand]
    private void Request()
    {
        ValidationMessage = null;
        if (ApproveMyself)
        {
            if (Attempt(() => TestReviews.SelfApprove(_sessionId, Comment, DateTime.Now), "Could not approve the test.") is { } refused)
            {
                ValidationMessage = refused;
                return;
            }

            _dialog.Close(this, new CloseDialogOptions { Success = true });
            return;
        }

        if (SelectedReviewer?.UserId is not { } reviewer)
        {
            ValidationMessage = HasNoReviewers ? NoReviewersText : "Choose the physicist who reviews the test.";
            return;
        }

        if (Attempt(() => TestReviews.Request(_sessionId, reviewer, DateTime.Now), "Could not request the review.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
