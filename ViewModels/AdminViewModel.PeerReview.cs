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

/// <summary>Administration › Practice › Peer Review (D306): which completed tests need another physicist's approval before signing.</summary>
public partial class AdminViewModel
{
    public IReadOnlyList<PeerReviewChoice> PeerReviewChoices { get; } =
        new[] { PeerReviewRule.Off, PeerReviewRule.FailedTests, PeerReviewRule.AllTests }.Select(r => new PeerReviewChoice(r)).ToList();

    [ObservableProperty] private PeerReviewChoice? _selectedPeerReviewChoice;

    private bool _loadingPeerReview;

    private void LoadPeerReview()
    {
        _ = Loading.Run("the peer review setting", TestReviews.ReadRule, rule =>
        {
            _loadingPeerReview = true;
            try
            {
                SelectedPeerReviewChoice = PeerReviewChoices.First(c => c.Rule == rule);
            }
            finally
            {
                _loadingPeerReview = false;
            }
        });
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
}
