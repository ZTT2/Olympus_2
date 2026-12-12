using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

/// <summary>
/// Review mode for peer reviewers (TST.15, over the peer review of D306): the reviewer can show only the tests worth a look (failed,
/// marginal, flagged, a sharp change from the previous test, or with notes), and Approve waits until each check of the reviewer
/// checklist is ticked. Inline comments pinned to a test wait for the comment thread (shared block 2).
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The checks a reviewer ticks before Approve.</summary>
    public static readonly IReadOnlyList<string> ReviewChecks =
    [
        "Failed and marginal results checked against their readings",
        "Each failure has a follow-up or a note",
        "Test equipment was in calibration on the test date",
        "Notes and findings read as the report will print them"
    ];

    /// <summary>The reviewer checklist, one tick per check.</summary>
    public IReadOnlyList<ReviewCheck> ReviewChecklist => _reviewChecklist ??= ReviewChecks.Select(c => new ReviewCheck(c, this)).ToList();

    private List<ReviewCheck>? _reviewChecklist;

    /// <summary>Every check of the reviewer checklist is ticked: Approve can go ahead.</summary>
    public bool ReviewChecklistDone => ReviewChecklist.All(c => c.IsChecked);

    /// <summary>The reviewer's "Only tests to look at" switch: the other cards are hidden.</summary>
    [ObservableProperty] private bool _reviewFocusOnly;

    partial void OnReviewFocusOnlyChanged(bool value)
    {
        foreach (var test in Tests) test.RefreshReviewFocus();
    }

    partial void OnIsReviewingChanged(bool value)
    {
        if (!value) ReviewFocusOnly = false;
        ApproveReviewCommand.NotifyCanExecuteChanged();
    }

    /// <summary>"4 of 18 tests to look at".</summary>
    public string ReviewFocusText => $"{Tests.Count(t => t.NeedsReviewerLook)} of {Tests.Count} tests to look at";

    internal void ReviewCheckChanged()
    {
        OnPropertyChanged(nameof(ReviewChecklistDone));
        OnPropertyChanged(nameof(ApproveReviewTip));
        ApproveReviewCommand.NotifyCanExecuteChanged();
    }
}

/// <summary>One check of the reviewer checklist.</summary>
public sealed partial class ReviewCheck(string text, TestSessionEditorViewModel owner) : ObservableObject
{
    public string Text { get; } = text;

    [ObservableProperty] private bool _isChecked;

    partial void OnIsCheckedChanged(bool value) => owner.ReviewCheckChanged();
}
