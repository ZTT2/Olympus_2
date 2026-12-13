using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Administration › Backups and recovery: the selected backup's notes (ADM.04 keep forever and label, ADM.07 Verify), kept in
/// <see cref="BackupNotes"/> beside the backups.
/// </summary>
public partial class AdminViewModel
{
    /// <summary>The label typed for the selected backup; saved with Save Label (or Enter).</summary>
    [ObservableProperty] private string? _backupLabel;

    /// <summary>True while Verify reads the selected backup.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(VerifyBackupCommand))]
    private bool _isVerifyingBackup;

    partial void OnSelectedBackupChanged(BackupInfo? value)
    {
        BackupLabel = value?.Label;
        VerifyBackupCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(SelectedBackupPinText));
    }

    /// <summary>"Keep Forever" or "Let Cleanup Remove It" for the selected backup.</summary>
    public string SelectedBackupPinText => SelectedBackup?.IsPinned == true ? "Stop Keeping Forever" : "Keep Forever";

    /// <summary>ADM.04: keeps the selected backup forever (automatic cleanup leaves it), or lets cleanup remove it again.</summary>
    [RelayCommand]
    private async Task ToggleKeepBackup()
    {
        if (SelectedBackup is not { } backup) return;
        var pin = !backup.IsPinned;
        if (!Try("Backups", () => BackupNotes.SetPinned(BackupService.Folder, backup.FileName, pin),
                pin ? $"{backup.FileName} is kept forever: automatic cleanup leaves it." : $"{backup.FileName} is no longer kept forever.",
                "The backup note could not be saved."))
            return;
        await ReloadKeepingSelection(backup.Path);
    }

    /// <summary>ADM.04: saves the typed label for the selected backup (blank removes it).</summary>
    [RelayCommand]
    private async Task SaveBackupLabel()
    {
        if (SelectedBackup is not { } backup) return;
        var label = BackupNotes.CleanLabel(BackupLabel);
        if (label == backup.Label) return;
        if (!Try("Backups", () => BackupNotes.SetLabel(BackupService.Folder, backup.FileName, label), failure: "The backup label could not be saved."))
            return;
        await ReloadKeepingSelection(backup.Path);
    }

    private bool CanVerifyBackup => SelectedBackup is not null && !IsVerifyingBackup;

    /// <summary>
    /// ADM.07: opens the selected backup read-only, runs the integrity check and counts the main tables (off the UI thread), and
    /// keeps the result with the backup: the row then says Verified today with the counts.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanVerifyBackup))]
    internal async Task VerifyBackup()
    {
        if (SelectedBackup is not { } backup) return;
        IsVerifyingBackup = true;
        try
        {
            var check = await Task.Run(() => BackupService.Validate(backup.Path));
            if (!Try("Verify", () => BackupNotes.RecordVerify(BackupService.Folder, backup.FileName, check, DateTime.Now),
                    failure: "The result could not be saved."))
                return;
            NotifyUser("Verify", check.IsValid ? $"{backup.FileName} is good: {check.Message}." : $"{backup.FileName} failed: {check.Message}",
                success: check.IsValid);
        }
        finally
        {
            IsVerifyingBackup = false;
        }

        await ReloadKeepingSelection(backup.Path);
    }

    private async Task ReloadKeepingSelection(string path)
    {
        await LoadBackups();
        SelectedBackup = Backups.FirstOrDefault(b => b.Path == path);
    }
}
