using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › About Olympus (this computer): the update channel (B3.12, Everyone or Pilot) and Roll Back to the version before the
/// last app update (B3.13, administrators, with a confirmation in place).
/// </summary>
public partial class SettingsViewModel
{
    public const string EveryoneChannelLabel = "Everyone";
    public const string PilotChannelLabel = "Pilot";

    /// <summary>The update channel choices, in the order of <see cref="AppUpdateChannel"/>.</summary>
    public IReadOnlyList<string> AppUpdateChannels { get; } = [EveryoneChannelLabel, PilotChannelLabel];

    private bool _loadingAppUpdateChannel;

    /// <summary>The update channel this computer follows; a change saves at once.</summary>
    [ObservableProperty] private string _selectedAppUpdateChannel = EveryoneChannelLabel;

    /// <summary>The settings the channel and the skipped version are saved in; tests set their own.</summary>
    internal Func<AppUpdateSettings> AppUpdateSettingsSource { get; set; } = () => AppUpdates.Settings;

    /// <summary>Saves the channel; tests replace it.</summary>
    internal Func<AppUpdateChannel, bool> SaveAppUpdateChannel { get; set; } = AppUpdates.SetChannel;

    /// <summary>The kept version (null: none); tests set their own reader.</summary>
    internal Func<RollbackPoint?> RollbackPointSource { get; set; } = () => AppRollback.Load();

    /// <summary>Runs the roll back (restore database?) and returns the message on failure; tests replace it.</summary>
    internal Func<bool, Task<string?>> RunRollBack { get; set; } = restore => AppRollback.RollBackAsync(AppUpdates.Backend, AppUpdates.Current,
        restore, DateTime.Now, version =>
        {
            AppUpdates.Settings.SkipVersion = version;
            AppUpdates.Settings.Save();
        });

    /// <summary>Restarts Olympus to install the version rolled back to; tests replace it.</summary>
    internal Action RestartForRollBack { get; set; } = AppUpdates.RestartNow;

    /// <summary>An administrator on an installed copy with a kept version: the roll back line shows.</summary>
    [ObservableProperty] private bool _canRollBack;

    /// <summary>"2.89.8 · kept on this computer · 212 MB · with a database snapshot".</summary>
    [ObservableProperty] private string _rollBackSummary = string.Empty;

    /// <summary>The confirmation under Roll Back… shows.</summary>
    [ObservableProperty] private bool _isRollBackConfirmShown;

    /// <summary>The confirmation's text: what happens.</summary>
    [ObservableProperty] private string _rollBackQuestion = string.Empty;

    /// <summary>A database snapshot was kept: the "also restore" box shows.</summary>
    [ObservableProperty] private bool _rollBackHasDatabase;

    /// <summary>Also restore the database snapshot from before the update (on by default when there is one).</summary>
    [ObservableProperty] private bool _rollBackRestoresDatabase = true;

    /// <summary>What the last roll back said when it failed; empty otherwise.</summary>
    [ObservableProperty] private string _rollBackMessage = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmRollBackCommand))]
    private bool _isRollingBack;

    private void LoadAppUpdateChoices()
    {
        _loadingAppUpdateChannel = true;
        SelectedAppUpdateChannel = AppUpdateSettingsSource().Channel == AppUpdateChannel.Pilot ? PilotChannelLabel : EveryoneChannelLabel;
        _loadingAppUpdateChannel = false;
        RefreshRollBack();
    }

    private void RefreshRollBack()
    {
        var point = GlobalConfig.currentUser?.IsAdministrator == true && AppUpdater.State != AppUpdateState.NotInstalled
            ? RollbackPointSource() : null;
        CanRollBack = point is not null && !AppUpdater.IsRollingBack;
        if (point is null)
        {
            IsRollBackConfirmShown = false;
            return;
        }

        RollBackHasDatabase = point.HasDatabase;
        RollBackRestoresDatabase = point.HasDatabase;
        RollBackSummary = $"{point.PreviousVersion} · kept on this computer · {BackupService.FormatSize(point.PackageBytes)}" +
                          (point.HasDatabase ? $" · with a database snapshot from {point.KeptAt:g}" : string.Empty);
        RollBackQuestion = $"Roll back to Olympus {point.PreviousVersion}? Olympus closes, installs {point.PreviousVersion} and starts again. " +
                           $"Olympus {point.UpdatedTo} is not installed again; a newer version installs as usual.";
    }

    partial void OnSelectedAppUpdateChannelChanged(string value)
    {
        if (_loadingAppUpdateChannel) return;
        var channel = value == PilotChannelLabel ? AppUpdateChannel.Pilot : AppUpdateChannel.Everyone;
        if (!SaveAppUpdateChannel(channel)) RollBackMessage = "Could not save the update channel.";
        // The new channel is asked at once on an installed copy.
        if (CanCheckForUpdates) CheckForUpdates();
    }

    [RelayCommand]
    private void AskRollBack()
    {
        RollBackMessage = string.Empty;
        IsRollBackConfirmShown = true;
    }

    [RelayCommand]
    private void CancelRollBack() => IsRollBackConfirmShown = false;

    [RelayCommand(CanExecute = nameof(CanConfirmRollBack))]
    private async Task ConfirmRollBack()
    {
        IsRollingBack = true;
        try
        {
            var failure = await RunRollBack(RollBackHasDatabase && RollBackRestoresDatabase);
            if (failure is not null)
            {
                RollBackMessage = failure;
                return;
            }

            IsRollBackConfirmShown = false;
            CanRollBack = false;
            RestartForRollBack();
        }
        finally
        {
            IsRollingBack = false;
        }
    }

    private bool CanConfirmRollBack() => !IsRollingBack;
}
