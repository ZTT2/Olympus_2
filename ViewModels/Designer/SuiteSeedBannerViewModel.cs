using System.IO;
using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// The test-suite upgrade banner shown on Home and in Admin: a failed seed, a postponed upgrade (the backup could
/// not be taken), the practice defaults that failed or were postponed, or the modalities whose local protocol file was replaced by the built-in one. Hidden when there
/// is nothing to say. <b>Try Again</b> (administrators only) re-runs the seed and refreshes.
/// </summary>
public partial class SuiteSeedBannerViewModel : ObservableObject
{
    private readonly Func<DateTime, SeedResult> _tryAgain;

    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private bool _isVisible;
    [ObservableProperty] private bool _canTryAgain;

    /// <summary>Reads the current seed state. <paramref name="tryAgain"/> is the seed re-run (tests replace it).</summary>
    public SuiteSeedBannerViewModel(Func<DateTime, SeedResult>? tryAgain = null)
    {
        _tryAgain = tryAgain ?? SuiteSeeder.TryAgain;
        Refresh();
    }

    /// <summary>Re-reads <see cref="SuiteSeeder"/> and updates the message and visibility.</summary>
    public void Refresh()
    {
        var lines = new List<string>();
        if (SuiteSeeder.State.PostponedReason is { Length: > 0 } reason)
            lines.Add($"The test suite upgrade is postponed because the backup could not be taken: {reason}");
        else if (SuiteSeeder.LastError is { Length: > 0 } error)
            lines.Add($"The test suites could not be set up: {error}");

        if (PracticeDefaults.PostponedReason is { Length: > 0 } practiceReason)
            lines.Add($"The practice suites are postponed because the backup could not be taken: {practiceReason}");
        else if (PracticeDefaults.LastError is { Length: > 0 } practiceError)
            lines.Add($"The practice suites could not be set up: {practiceError}");

        var fallbacks = SuiteSeeder.Fallbacks;
        if (fallbacks.Count > 0)
            lines.Add($"The local test protocol file could not be imported for {string.Join(", ", fallbacks)}; the built-in protocol was used.");

        Message = string.Join(Environment.NewLine, lines);
        IsVisible = lines.Count > 0;
        CanTryAgain = IsVisible && (SuiteSeeder.State.PostponedReason is not null || SuiteSeeder.LastError is { Length: > 0 }
                                    || PracticeDefaults.PostponedReason is not null || PracticeDefaults.LastError is { Length: > 0 })
                      && HomeViewModel.CanOpenAdmin;
    }

    /// <summary>Re-runs the seed (taking the backup first if needed) and refreshes the banner.</summary>
    [RelayCommand(CanExecute = nameof(CanTryAgain))]
    public void TryAgain()
    {
        try { _tryAgain(DateTime.Now); }
        catch (IOException e) { Message = e.Message; IsVisible = true; return; }
        catch (UnauthorizedAccessException e) { Message = e.Message; IsVisible = true; return; }
        Refresh();
    }

    partial void OnCanTryAgainChanged(bool value) => TryAgainCommand.NotifyCanExecuteChanged();
}
