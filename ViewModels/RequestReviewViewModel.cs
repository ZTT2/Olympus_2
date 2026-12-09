using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Request Review… (D306): pick the physicist who reviews a completed test before it is signed (never yourself).</summary>
public partial class RequestReviewViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int _sessionId;

    public RequestReviewViewModel(DialogManager dialog, int sessionId, string summary, IReadOnlyList<User> reviewers)
    {
        _dialog = dialog;
        _sessionId = sessionId;
        Summary = summary;
        Reviewers = reviewers.OrderBy(u => u.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        _selectedReviewer = Reviewers.Count == 1 ? Reviewers[0] : null;
    }

    /// <summary>The test: "Annual survey, 12/1/2026".</summary>
    public string Summary { get; }

    /// <summary>Every other account that may sign tests (physicists and administrators).</summary>
    public IReadOnlyList<User> Reviewers { get; }

    public bool HasNoReviewers => Reviewers.Count == 0;

    [ObservableProperty] private User? _selectedReviewer;
    [ObservableProperty] private string? _validationMessage;

    partial void OnSelectedReviewerChanged(User? value) => ValidationMessage = null;

    [RelayCommand]
    private void Request()
    {
        ValidationMessage = null;
        if (SelectedReviewer?.UserId is not { } reviewer)
        {
            ValidationMessage = "Choose the physicist who reviews the test.";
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
