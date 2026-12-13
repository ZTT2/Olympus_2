using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>One choice of Administration › Practice › Peer Review: Off, Failed tests only, All tests.</summary>
public sealed record PeerReviewChoice(PeerReviewRule Rule)
{
    public string Label => Rule switch
    {
        PeerReviewRule.FailedTests => "Failed tests only",
        PeerReviewRule.AllTests => "All tests",
        _ => "Off"
    };

    public override string ToString() => Label;
}

/// <summary>One choice of Administration › Practice › Peer Review › Who reviews (D326): Self-approval, Peer review, Senior reviewers.</summary>
public sealed record ReviewerRuleChoice(ReviewerRule Rule)
{
    public string Label => TestReviews.Label(Rule);

    public override string ToString() => Label;
}

/// <summary>
/// Administration › Practice › Peer Review (D306): which completed tests need an approval before signing, and who reviews them
/// (D326: the author itself, any other physicist, or only the senior reviewers).
/// </summary>
public partial class AdminViewModel
{
    public IReadOnlyList<PeerReviewChoice> PeerReviewChoices { get; } =
        new[] { PeerReviewRule.Off, PeerReviewRule.FailedTests, PeerReviewRule.AllTests }.Select(r => new PeerReviewChoice(r)).ToList();

    [ObservableProperty] private PeerReviewChoice? _selectedPeerReviewChoice;

    public IReadOnlyList<ReviewerRuleChoice> ReviewerRuleChoices { get; } =
        new[] { ReviewerRule.SelfApproval, ReviewerRule.PeerReview, ReviewerRule.SeniorReviewers }.Select(r => new ReviewerRuleChoice(r)).ToList();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ReviewerRuleHint))] private ReviewerRuleChoice? _selectedReviewerRuleChoice;

    /// <summary>What the chosen reviewer rule means, under its picker.</summary>
    public string ReviewerRuleHint => SelectedReviewerRuleChoice?.Rule switch
    {
        ReviewerRule.SelfApproval => "The author may approve their own test (for a solo practice), or ask another physicist. The approval shows as Self-approved on the test, the report and the audit trail. A trainee's test is never self-approved.",
        ReviewerRule.SeniorReviewers => "Tests go only to the accounts marked Senior reviewer in User Accounts, and only they approve or return them. A trainee's test still goes to its supervisor.",
        _ => "Any other physicist reviews the test. Nobody reviews their own test."
    };

    private bool _loadingPeerReview;

    /// <summary>Shows the stored rules (part of the Practice tab's content).</summary>
    private void ApplyPeerReview(PeerReviewRule rule, ReviewerRule reviewers, bool suiteApproval)
    {
        _loadingPeerReview = true;
        try
        {
            SelectedPeerReviewChoice = PeerReviewChoices.First(c => c.Rule == rule);
            SelectedReviewerRuleChoice = ReviewerRuleChoices.First(c => c.Rule == reviewers);
            SuitePublishApproval = suiteApproval;
        }
        finally
        {
            _loadingPeerReview = false;
        }
    }

    // A new choice is saved at once, as the idle lock is.
    partial void OnSelectedPeerReviewChoiceChanged(PeerReviewChoice? value)
    {
        if (_loadingPeerReview || value is null) return;
        _ = Try("Peer review", () => TestReviews.SaveRule(value.Rule),
            value.Rule switch
            {
                PeerReviewRule.FailedTests => "Tests with a failed item now need a peer review before they are signed.",
                PeerReviewRule.AllTests => "Every test now needs a peer review before it is signed.",
                _ => "Tests no longer need a peer review before they are signed (a trainee's test still does)."
            },
            "Could not save the peer review setting.");
    }

    partial void OnSelectedReviewerRuleChoiceChanged(ReviewerRuleChoice? value)
    {
        if (_loadingPeerReview || value is null) return;
        _ = Try("Peer review", () => TestReviews.SaveReviewerRule(value.Rule),
            value.Rule switch
            {
                ReviewerRule.SelfApproval => "Authors may now approve their own tests (Self-approval).",
                ReviewerRule.SeniorReviewers => "Tests now go only to senior reviewers for review.",
                _ => "Any other physicist now reviews a test (Peer review)."
            },
            "Could not save who reviews tests.");
    }

    /// <summary>Administration › Practice › Test Suite Approval (SUI.13): publishing a suite needs a second administrator.</summary>
    [ObservableProperty] private bool _suitePublishApproval;

    partial void OnSuitePublishApprovalChanged(bool value)
    {
        if (_loadingPeerReview) return;
        _ = Try("Test suite approval", () => Olympus_2.Models.Testing.Suites.SuiteApprovals.SetRequired(value),
            value ? "A test suite now publishes only after another administrator approves it." : "Any administrator now publishes a test suite without an approval.",
            "Could not save the test suite approval setting.");
    }
}
