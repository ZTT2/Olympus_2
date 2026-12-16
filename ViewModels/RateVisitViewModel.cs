using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One of the five stars; it is on when the rating reaches it.</summary>
public sealed partial class RatingStar(int number) : ObservableObject
{
    public int Number { get; } = number;
    public string Name => $"{Number} of 5";
    [ObservableProperty] private bool _isOn;
}

/// <summary>Rate the Visit (Q48): 1 to 5 stars and a line about the visit of an acknowledged report, or a change of it within 7 days.</summary>
public sealed partial class RateVisitViewModel : ViewModelBase
{
    private static readonly string[] Words = ["Poor", "Fair", "Good", "Very good", "Excellent"];

    private readonly DialogManager _dialog;
    private readonly int _sessionId;
    private readonly Func<DateTime> _now;

    public RateVisitViewModel(DialogManager dialog, ClientReport report, Func<DateTime>? now = null)
    {
        _dialog = dialog;
        _sessionId = report.SessionId;
        _now = now ?? (() => DateTime.Now);
        IsChange = report.Rating is not null;
        Visit = $"{report.SiteName} · {report.TestDate.ToString("D", CultureInfo.CurrentCulture)}";
        Stars = Enumerable.Range(1, 5).Select(n => new RatingStar(n)).ToList();
        Comment = report.Rating?.Comment;
        Rating = report.Rating?.Stars ?? 0;
    }

    public bool IsChange { get; }
    public string Title => IsChange ? "Change Your Rating" : "Rate the Visit";
    public string Visit { get; }
    public string Lead => $"Your medical physicist's practice sees your rating with your name. You can change it for {SiteReportWrites.RatingDays} days.";
    public IReadOnlyList<RatingStar> Stars { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RatingText))]
    private int _rating;

    partial void OnRatingChanged(int value)
    {
        foreach (var star in Stars) star.IsOn = star.Number <= value;
        ValidationMessage = null;
    }

    public string RatingText => Rating is >= 1 and <= 5 ? $"{Rating} of 5 · {Words[Rating - 1]}" : "Choose 1 to 5 stars";

    [ObservableProperty] private string? _comment;
    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void Pick(RatingStar? star)
    {
        if (star is not null) Rating = star.Number;
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = Rating == 0 ? "Choose 1 to 5 stars." : Attempt(() => VisitRatings.Rate(_sessionId, Rating, Comment, _now()), "Could not save the rating.");
        if (ValidationMessage is null) _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
