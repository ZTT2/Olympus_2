using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

/// <summary>
/// Review meeting (FUP.10): steps through the open follow-ups shown (the filters and sort on screen) one at a time in a large panel,
/// for a call with the site. Mark Site Told, Assign and Resolve work on the follow-up shown (the page's own commands, with Undo);
/// Previous / Next move on, keys T, A, R and the arrows (<c>FollowUpsView.axaml.cs</c>). Nothing is stored for the review itself.
/// </summary>
public partial class FollowUpsViewModel
{
    private List<int> _reviewIds = new();
    private int _reviewTold, _reviewAssigned, _reviewResolved;
    // The rows as last seen (a resolved follow-up leaves the page's open list) and the ones resolved in this meeting.
    private readonly Dictionary<int, IssueRow> _reviewSeen = new();
    private readonly HashSet<int> _reviewClosed = new();

    /// <summary>The review meeting panel covers the list.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsNotReviewing))] private bool _isReviewing;

    public bool IsNotReviewing => !IsReviewing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReviewRow), nameof(ReviewPosition), nameof(CanReviewPrevious), nameof(CanReviewNext), nameof(ReviewIsOpen))]
    private int _reviewIndex;

    private int? ReviewId => ReviewIndex >= 0 && ReviewIndex < _reviewIds.Count ? _reviewIds[ReviewIndex] : null;

    /// <summary>The follow-up shown, as the page holds it now, else as last seen (resolved in this meeting); null when never seen.</summary>
    public IssueRow? ReviewRow
    {
        get
        {
            if (ReviewId is not { } id) return null;
            if (_all.FirstOrDefault(r => r.Issue.Id == id) is { } row) return _reviewSeen[id] = row;
            return _reviewSeen.GetValueOrDefault(id);
        }
    }

    /// <summary>"Review · 3 of 11".</summary>
    public string ReviewPosition => _reviewIds.Count == 0 ? "Review" : $"Review · {ReviewIndex + 1} of {_reviewIds.Count}";

    public bool CanReviewPrevious => ReviewIndex > 0;
    public bool CanReviewNext => ReviewIndex < _reviewIds.Count - 1;

    /// <summary>The follow-up shown is still open (resolved in this meeting: its actions are off).</summary>
    public bool ReviewIsOpen => ReviewRow?.Issue.IsOpen == true && ReviewId is { } id && !_reviewClosed.Contains(id);

    /// <summary>The follow-up shown was resolved in this meeting.</summary>
    public bool ReviewWasResolved => ReviewId is { } id && _reviewClosed.Contains(id);

    /// <summary>*Review Meeting*: starts with the first open follow-up shown.</summary>
    [RelayCommand]
    private void StartReview()
    {
        var ids = Items.Where(r => r.Issue.IsOpen).Select(r => r.Issue.Id).Distinct().ToList();
        if (ids.Count == 0)
        {
            NotifyUser("Follow-ups", "No open follow-up is shown to review.", success: false);
            return;
        }

        SetSelectedRows(Array.Empty<IssueRow>());   // the actions work on the follow-up shown, never on rows selected in the list
        _reviewIds = ids;
        (_reviewTold, _reviewAssigned, _reviewResolved) = (0, 0, 0);
        _reviewSeen.Clear();
        _reviewClosed.Clear();
        ReviewIndex = 0;
        IsReviewing = true;
        ShowReviewRow();
    }

    /// <summary>*End Review* (Esc): back to the list, with what was done in the meeting.</summary>
    [RelayCommand]
    private void EndReview()
    {
        if (!IsReviewing) return;
        IsReviewing = false;
        NotifyUser("Follow-ups", ReviewSummary(_reviewIds.Count, _reviewTold, _reviewAssigned, _reviewResolved));
    }

    /// <summary>"Reviewed 11 follow-ups: 3 told, 2 assigned, 1 resolved."</summary>
    public static string ReviewSummary(int count, int told, int assigned, int resolved)
    {
        var done = new List<string>();
        if (told > 0) done.Add($"{told} told");
        if (assigned > 0) done.Add($"{assigned} assigned");
        if (resolved > 0) done.Add($"{resolved} resolved");
        var head = $"Reviewed {count} {(count == 1 ? "follow-up" : "follow-ups")}";
        return done.Count == 0 ? head + "." : $"{head}: {string.Join(", ", done)}.";
    }

    [RelayCommand]
    private void ReviewNext()
    {
        if (!CanReviewNext) return;
        ReviewIndex++;
        ShowReviewRow();
    }

    [RelayCommand]
    private void ReviewPrevious()
    {
        if (!CanReviewPrevious) return;
        ReviewIndex--;
        ShowReviewRow();
    }

    /// <summary>*Mark Told* (T): the site was told today about the follow-up shown.</summary>
    [RelayCommand]
    private async Task ReviewMarkTold()
    {
        if (!ShowReviewRow() || ReviewRow is not { IsSiteNotTold: true }) return;
        await MarkSiteToldCommand.ExecuteAsync(null);
        if (ReviewRow?.Issue.NotifiedDate is not null) _reviewTold++;
        RaiseReview();
    }

    /// <summary>*Assign* (A, or a recent name): makes the name responsible for the follow-up shown.</summary>
    [RelayCommand]
    private async Task ReviewAssign(string? name)
    {
        if (!ShowReviewRow() || !ReviewIsOpen) return;
        var before = ReviewRow?.Issue.Responsible;
        await AssignCommand.ExecuteAsync(name);
        if (!string.Equals(ReviewRow?.Issue.Responsible, before, StringComparison.Ordinal)) _reviewAssigned++;
        RaiseReview();
    }

    /// <summary>*Resolve* (R): closes the follow-up shown with the resolution typed, then shows the next one.</summary>
    [RelayCommand]
    private async Task ReviewResolve()
    {
        if (!ShowReviewRow() || !ReviewIsOpen) return;
        var id = ReviewId!.Value;
        await ResolveCommand.ExecuteAsync(null);
        if (_all.FirstOrDefault(r => r.Issue.Id == id) is not { Issue.IsOpen: true })
        {
            _reviewClosed.Add(id);
            _reviewResolved++;
            if (CanReviewNext) ReviewIndex++;
        }
        ShowReviewRow();
    }

    /// <summary>Puts the follow-up shown in the sheet's fields (the page's commands work on <see cref="Selected"/>); false when it is gone.</summary>
    private bool ShowReviewRow()
    {
        var row = ReviewRow;
        var open = row is not null && ReviewIsOpen;
        if (!open) Selected = null;
        else if (!ReferenceEquals(Selected, row)) Selected = row;
        RaiseReview();
        return open;
    }

    private void RaiseReview()
    {
        OnPropertyChanged(nameof(ReviewRow));
        OnPropertyChanged(nameof(ReviewIsOpen));
        OnPropertyChanged(nameof(ReviewWasResolved));
        OnPropertyChanged(nameof(ReviewPosition));
        OnPropertyChanged(nameof(CanReviewNext));
        OnPropertyChanged(nameof(CanReviewPrevious));
    }
}
