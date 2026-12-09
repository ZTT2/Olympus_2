using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Tour;

/// <summary>
/// The first-run tour (glossary "First-run tour"): the "Take a quick tour?" offer at an account's first sign-in (Start, Not Now,
/// Don't Ask Again; kept per account in <c>tour.json</c> by <see cref="TourStateStore"/>), then the steps of
/// <see cref="TourSteps.For"/>, one callout at a time with Back, Next and Skip. <c>Views/TourLayerView</c> draws the offer and the
/// callout over the shell, next to the step's named control. Settings › Take the Tour Again starts it again.
/// </summary>
public partial class TourViewModel : ObservableObject
{
    private readonly TourStateStore _store;
    private readonly Action<ApplicationPageNames> _openPage;
    private IReadOnlyList<TourStep> _steps = [];
    private int? _userId;

    /// <param name="store">Where the account's answer is kept.</param>
    /// <param name="openPage">Opens a step's page (the shell's sidebar commands, which check access).</param>
    public TourViewModel(TourStateStore store, Action<ApplicationPageNames> openPage)
    {
        _store = store;
        _openPage = openPage;
    }

    /// <summary>The "Take a quick tour?" card is shown.</summary>
    [ObservableProperty] private bool _isOffered;

    /// <summary>A step's callout is shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Current), nameof(Title), nameof(Text), nameof(ProgressText))]
    private bool _isActive;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Current), nameof(Title), nameof(Text), nameof(ProgressText), nameof(CanGoBack), nameof(NextText))]
    private int _stepIndex;

    /// <summary>The step shown, or null while the tour is not running.</summary>
    public TourStep? Current => IsActive && StepIndex >= 0 && StepIndex < _steps.Count ? _steps[StepIndex] : null;

    public string Title => Current?.Title ?? string.Empty;
    public string Text => Current?.Text ?? string.Empty;

    /// <summary>"3 of 9".</summary>
    public string ProgressText => Current is null ? string.Empty : $"{StepIndex + 1} of {_steps.Count}";

    public bool CanGoBack => StepIndex > 0;

    /// <summary>Next, or Finish on the last step.</summary>
    public string NextText => StepIndex >= _steps.Count - 1 ? "Finish" : "Next";

    /// <summary>The account has a tour (administrators, physicists and client accounts; not trainees).</summary>
    public static bool IsAvailableFor(User? user) => TourSteps.For(user).Count > 0;

    /// <summary>
    /// At sign-in: shows the offer unless the account has taken the tour or chose Don't Ask Again (Not Now asks again at the next
    /// sign-in). A running tour of the account signed out before is closed.
    /// </summary>
    public void OfferIfFirstRun(User? user)
    {
        Close();
        _userId = user?.UserId;
        _steps = TourSteps.For(user);
        IsOffered = _userId is { } id && _steps.Count > 0 && _store.Load(id) is { Taken: false, DontAsk: false };
    }

    /// <summary>Starts the tour for the signed-in account (the offer's Start, Settings › Take the Tour Again).</summary>
    public void Start(User? user)
    {
        _userId = user?.UserId;
        _steps = TourSteps.For(user);
        IsOffered = false;
        if (_steps.Count == 0) return;
        Remember(state => state.Taken = true);
        IsActive = true;
        ShowStep(0);
    }

    /// <summary>The offer's Start: the account the offer was made for.</summary>
    [RelayCommand]
    private void StartTour() => Start(GlobalConfig.currentUser);

    /// <summary>The offer's Not Now: asked again at the next sign-in.</summary>
    [RelayCommand]
    private void NotNow() => IsOffered = false;

    /// <summary>The offer's Don't Ask Again: never offered again on this computer (Settings still starts it).</summary>
    [RelayCommand]
    private void DontAskAgain()
    {
        Remember(state => state.DontAsk = true);
        IsOffered = false;
    }

    [RelayCommand]
    private void Next()
    {
        if (StepIndex >= _steps.Count - 1) Close();
        else ShowStep(StepIndex + 1);
    }

    [RelayCommand]
    private void Back()
    {
        if (StepIndex > 0) ShowStep(StepIndex - 1);
    }

    /// <summary>Skip (and Escape): closes the tour.</summary>
    [RelayCommand]
    private void Skip() => Close();

    private void Close()
    {
        IsActive = false;
        StepIndex = 0;
        OnPropertyChanged(nameof(Current));
    }

    private void ShowStep(int index)
    {
        var step = _steps[index];
        if (step.Page is { } page) _openPage(page);
        StepIndex = index;
        // Same index again (Start on step 1 after a finished tour) still tells the layer to place the callout.
        OnPropertyChanged(nameof(Current));
    }

    private void Remember(Action<TourUserState> change)
    {
        if (_userId is not { } id) return;
        var state = _store.Load(id);
        change(state);
        _store.Save(id, state);
    }
}
