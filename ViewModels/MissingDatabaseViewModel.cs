using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Database Not Found page (Q86): in place of the sign-in page when this practice was used before and its database file is gone or
/// empty (<see cref="DatabaseEncryption.IsMissing"/>). Restore a backup, look in the folder, or start empty after a typed word.
/// </summary>
public sealed partial class MissingDatabaseViewModel : PageViewModel
{
    public MissingDatabaseViewModel()
    {
        PageName = ApplicationPageNames.UnlockDatabase;   // the same place in the shell: before sign-in, while the database is locked
        Backups = DatabaseEncryption.BackupsToRestore();
        _selectedBackup = Backups.FirstOrDefault();
    }

    public string Title => "Database Not Found";

    public string Description =>
        $"{(Practices.HasSeveral ? Practices.Open.Name : "Olympus")} was used on this computer before, but its database file is missing or empty. " +
        "Nothing was changed. If the file is on a drive that is not connected, or another program moved it, put it back and start Olympus again.";

    public string FileText => $"Expected file: {GlobalConfig.currentDBPath}";

    public IReadOnlyList<BackupInfo> Backups { get; }
    public bool HasBackups => Backups.Count > 0;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private BackupInfo? _selectedBackup;

    /// <summary>Shown when this computer's key does not open the backup.</summary>
    [ObservableProperty] private bool _needsRecoveryKey;

    [ObservableProperty] private string? _recoveryKeyText;

    /// <summary>The word for an empty start.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(StartEmptyCommand))]
    private string? _typedWord;

    /// <summary>The password of the new database's administrator (Start Empty).</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(StartEmptyCommand))]
    private string? _newPassword;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(StartEmptyCommand))]
    private string? _repeatedPassword;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(RestoreCommand), nameof(StartEmptyCommand))]
    private bool _isBusy;

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    partial void OnSelectedBackupChanged(BackupInfo? value)
    {
        NeedsRecoveryKey = false;
        Message = null;
    }

    private bool CanRestore() => SelectedBackup is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private async Task Restore()
    {
        if (SelectedBackup is not { } backup) return;
        Message = null;
        IsBusy = true;
        string? problem = null;
        var needsKey = false;
        var key = NeedsRecoveryKey ? RecoveryKeyText : null;
        var failure = await AttemptAsync(
            () => Loader.Heavy(() => problem = DatabaseEncryption.RestoreMissing(backup.Path, key, DateTime.Now, out needsKey)),
            "Could not restore the backup.");
        IsBusy = false;
        NeedsRecoveryKey |= needsKey;
        Message = failure ?? problem;
        if (HasMessage) return;
        RecoveryKeyText = null;
        DatabaseEncryption.ContinueAfterMissing();
    }

    private bool CanStartEmpty() => !IsBusy && !string.IsNullOrEmpty(NewPassword) && !string.IsNullOrEmpty(RepeatedPassword) && string.Equals(TypedWord?.Trim(), DatabaseEncryption.StartEmptyWord, StringComparison.Ordinal);

    [RelayCommand(CanExecute = nameof(CanStartEmpty))]
    private async Task StartEmpty()
    {
        Message = Practices.AdministratorPasswordProblem(NewPassword)
                  ?? (NewPassword == RepeatedPassword ? null : "The two passwords are not the same.");
        if (HasMessage) return;
        var (password, word) = (NewPassword!, TypedWord);
        IsBusy = true;
        string? problem = null;
        var failure = await AttemptAsync(async () =>
        {
            var hash = await Loader.Heavy(() => Olympus.Sync.Contracts.PasswordHasher.Hash(password));
            problem = DatabaseEncryption.StartEmpty(word, hash, DateTime.Now);
        }, "Could not start with an empty database.");
        IsBusy = false;
        Message = failure ?? problem;
        if (HasMessage) return;
        NewPassword = RepeatedPassword = null;
        DatabaseEncryption.ContinueAfterMissing();
    }

    [RelayCommand]
    private static Task OpenFolder() =>
        LauncherService.OpenFolderAsync(null, Directory.Exists(BackupService.Folder) ? BackupService.Folder : GlobalConfig.appFolder);
}
