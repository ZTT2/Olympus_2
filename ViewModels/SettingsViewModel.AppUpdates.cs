using System;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › About Olympus › Updates (D340, this computer): the updater's state in one sentence, Check for Updates and,
/// once an app update is downloaded, Restart Now. Follows <see cref="AppUpdater.Changed"/> while the page is open.
/// </summary>
public partial class SettingsViewModel
{
    private bool _followingAppUpdates;
    private AppUpdater? _appUpdater;
    private Dispatcher? _appUpdatesDispatcher;

    /// <summary>"Olympus is up to date. Last checked at 10:42.", "Olympus 2.89.0 is ready. …" and so on.</summary>
    [ObservableProperty] private string _appUpdateStatus = string.Empty;

    /// <summary>An installed copy that is not checking or downloading: Check for Updates may run.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    private bool _canCheckForUpdates;

    /// <summary>An app update is downloaded: Restart Now shows.</summary>
    [ObservableProperty] private bool _isAppUpdateReady;

    /// <summary>The updater the page shows; tests set it before the About section loads.</summary>
    internal AppUpdater AppUpdater
    {
        get => _appUpdater ??= AppUpdates.Current;
        set => _appUpdater = value;
    }

    /// <summary>The last check the page started (tests await it).</summary>
    internal Task AppUpdateCheckTask { get; private set; } = Task.CompletedTask;

    private void LoadAppUpdates()
    {
        if (!_followingAppUpdates)
        {
            _appUpdatesDispatcher = Dispatcher.UIThread;
            AppUpdater.Changed += OnAppUpdaterChanged;
            _followingAppUpdates = true;
        }

        RefreshAppUpdates();
        LoadAppUpdateChoices();
    }

    private void StopFollowingAppUpdates()
    {
        if (_followingAppUpdates) AppUpdater.Changed -= OnAppUpdaterChanged;
        _followingAppUpdates = false;
    }

    private void OnAppUpdaterChanged()
    {
        var dispatcher = _appUpdatesDispatcher ?? Dispatcher.UIThread;
        if (dispatcher.CheckAccess()) RefreshAppUpdates();
        else dispatcher.Post(RefreshAppUpdates);
    }

    private void RefreshAppUpdates()
    {
        var state = AppUpdater.State;
        AppUpdateStatus = AppUpdater.StatusText;
        CanCheckForUpdates = state is AppUpdateState.Idle or AppUpdateState.Failed or AppUpdateState.Ready;
        IsAppUpdateReady = state == AppUpdateState.Ready;
    }

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private void CheckForUpdates() => AppUpdateCheckTask = AppUpdater.CheckNowAsync();

    [RelayCommand]
    private static void RestartToUpdate() => AppUpdates.RestartNow();
}
