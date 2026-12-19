using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// Reviews for me (D306): the completed tests other physicists (or the signed-in physicist's trainees) asked this account to
/// review, as a Dashboard card and as the worklist's "Reviews for me" group. Review opens the test read-only, over its unit's
/// Test Results tab, with Approve and Return with Comments.
/// </summary>
public partial class DashboardViewModel
{
    /// <summary>The tests waiting for your review, oldest request first.</summary>
    public BulkObservableCollection<ReviewRequest> ReviewsForMe { get; } = new();

    /// <summary>The card shows only when a review is waiting.</summary>
    public bool HasReviewsForMe => ReviewsForMe.Count > 0;

    /// <summary>The card's header hint: "2 tests".</summary>
    public string ReviewsForMeText => ReviewsForMe.Count.Plural("test");

    private void LoadReviewsForMe()
    {
        var user = CurrentUser;
        _ = Loading.RunHeavy("the reviews waiting for you",
            () => user is { CanUsePhysicistApplications: true, UserId: { } id } ? TestReviews.ForReviewer(id) : new List<ReviewRequest>(),
            reviews =>
            {
                _allReviews = reviews;
                ShowReviewsForMe();
            });
    }

    private IReadOnlyList<ReviewRequest> _allReviews = [];

    /// <summary>The reviews of the chosen site group.</summary>
    private void ShowReviewsForMe()
    {
        ReviewsForMe.ReplaceAll(_allReviews.Where(r => GroupChoice.Keep(r.SiteId)).ToList());
        OnPropertyChanged(nameof(HasReviewsForMe));
        OnPropertyChanged(nameof(ReviewsForMeText));
        ShowNextActions();
    }

    /// <summary>Review: the test open read-only in the testing dialog (Approve, Return with Comments), over its unit's Test Results tab.</summary>
    [RelayCommand]
    private void OpenReview(ReviewRequest? review)
    {
        if (review is null) return;
        OpenRequested?.Invoke(DashboardDestination.ExistingTest(review.SiteId, review.UnitId, review.SessionId));
    }
}
