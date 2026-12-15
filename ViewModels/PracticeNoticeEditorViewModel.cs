using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>Administration › Practice › Practice notice (Q83): post the one line every staff member sees at the top until Got it, or remove it.</summary>
public sealed partial class PracticeNoticeEditorViewModel : ViewModelBase
{
    private readonly Func<DateTime> _today;

    public PracticeNoticeEditorViewModel(Func<DateTime>? today = null)
    {
        _today = today ?? (() => DateTime.Today);
        Load();
    }

    [ObservableProperty] private string? _text;
    [ObservableProperty] private DateTime? _endDate;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private string _showingText = "No notice is showing.";
    [ObservableProperty] private bool _hasNotice;

    public int MaxLength => PracticeNotices.MaxLength;

    /// <summary>Reads what is showing now.</summary>
    public void Load()
    {
        if (PracticeNotices.Current(_today()) is { } notice)
        {
            HasNotice = true;
            ShowingText = $"Showing now: \"{notice.Text}\"" + (notice.EndsOn is { } end ? $", until {end:d MMM yyyy}" : ", until you remove it");
        }
        else
        {
            HasNotice = false;
            ShowingText = "No notice is showing.";
        }
    }

    [RelayCommand]
    private void Post()
    {
        Message = null;
        if (PracticeNotices.Problem(Text, EndDate, _today()) is { } problem)
        {
            Message = problem;
            return;
        }

        if (Attempt(() => PracticeNotices.Post(Text!, EndDate, _today()), "Could not post the notice.") is { } failed)
        {
            Message = failed;
            return;
        }

        Text = null;
        EndDate = null;
        Message = "Posted. Staff see it until they press Got it.";
        Load();
    }

    [RelayCommand]
    private void Remove()
    {
        Message = null;
        if (Attempt(PracticeNotices.Clear, "Could not remove the notice.") is { } failed)
        {
            Message = failed;
            return;
        }

        Message = "Removed.";
        Load();
    }
}
