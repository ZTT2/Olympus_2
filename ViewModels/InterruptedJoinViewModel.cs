using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Joining Was Interrupted page (Q86): in place of the sign-in page when a crash stopped a join of a sync service
/// (<see cref="DatabaseEncryption.InterruptedJoin"/>). It offers the copy that this join made, and no other file.
/// </summary>
public sealed partial class InterruptedJoinViewModel : PageViewModel
{
    private readonly DatabaseEncryption.InterruptedJoinCopy? _join;

    public InterruptedJoinViewModel() : this(DatabaseEncryption.InterruptedJoin) { }

    internal InterruptedJoinViewModel(DatabaseEncryption.InterruptedJoinCopy? join)
    {
        _join = join;
        Backups = NeedsOtherBackup ? DatabaseEncryption.BackupsToRestore().Where(b => b.FileName != join?.Note.File).ToList() : [];
        _selectedBackup = Backups.FirstOrDefault();
        PageName = ApplicationPageNames.UnlockDatabase;   // the same place in the shell: before sign-in, while the database is locked
    }

    public string Title => "Joining Was Interrupted";

    /// <summary>The service's records are all here and a person can sign in: going on is the normal way.</summary>
    public bool IsComplete => _join?.HasEnded == true;

    public string Description =>
        (IsComplete
            ? "This computer has all records of the sync service, but Olympus could not note the end of joining. You can go on."
            : $"Olympus closed while this computer joined {(Practices.HasSeveral ? Practices.Open.Name + " to " : "")}the sync service, so the new database is not complete.") +
        (IsCopyMissing ? "" : IsComplete ? " The database from before joining is in Admin › Backups." : " The database from before joining was kept.");

    public bool IsCopyMissing => _join?.IsCopyMissing == true;
    public bool CanPutBack => !IsCopyMissing && !IsComplete;

    public string CopyText => _join?.IsCopyDamaged == true
        ? $"The database from before joining is damaged or can't be read: {_join.Note.File}."
        : IsCopyMissing
        ? $"The database from before joining is not in the backup folder: {_join?.Note.File}. If you moved it, put it back and start Olympus again."
        : $"Kept copy: {_join?.Note.File}";

    /// <summary>Nobody can sign in and the copy is gone: the backups of this practice.</summary>
    public bool NeedsOtherBackup => _join?.NeedsOtherBackup == true;

    public IReadOnlyList<BackupInfo> Backups { get; }
    public bool HasBackups => Backups.Count > 0;
    public bool HasNoBackups => NeedsOtherBackup && !HasBackups;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private BackupInfo? _selectedBackup;

    /// <summary>What a put-back takes away, when somebody can have worked in the new database; null otherwise.</summary>
    public string? LossText
    {
        get
        {
            if (!CanPutBack || _join is not { HasAccounts: true } join) return null;
            var since = BackupInfo.DateOf(join.Note.File) is { } joined ? $" since {joined.ToString("g", CultureInfo.CurrentCulture)}" : "";
            return $"Putting the old database back takes away the work done here{since}. " +
                   (join.Unsent == 0 ? "The sync service has all of it. " : $"The sync service does not have {join.Unsent.Plural("change")} of it. ") +
                   "Olympus first keeps a copy of the new database in the backup folder.";
        }
    }

    public bool HasLossText => LossText is not null;

    /// <summary>The put-back takes work away that is nowhere else: it asks for the word.</summary>
    public bool NeedsWord => CanPutBack && _join?.NeedsWord == true;

    public static string WordLabel => $"To go on, type {DatabaseEncryption.PutBackWord}";

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(PutBackCommand))]
    private string _typedWord = string.Empty;

    /// <summary>The new database has accounts already, so a person can sign in and the sync goes on.</summary>
    public bool CanKeep => _join?.HasAccounts == true;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(PutBackCommand), nameof(KeepCommand), nameof(RestoreCommand))]
    private bool _isBusy;

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    private bool IsFree() => !IsBusy;

    private bool MayPutBack() => IsFree() && (!NeedsWord || TypedWord.Trim() == DatabaseEncryption.PutBackWord);

    [RelayCommand(CanExecute = nameof(MayPutBack))]
    private Task PutBack()
    {
        var typed = TypedWord;
        return Decide(() => SyncJoining.PutBackInterrupted(DateTime.Now, typed: typed), "Could not put the database back.");
    }

    private bool CanRestore() => IsFree() && SelectedBackup is not null;

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private Task Restore()
    {
        var backup = SelectedBackup;
        return Decide(() => SyncJoining.PutBackInterrupted(DateTime.Now, backup), "Could not restore the backup.");
    }

    [RelayCommand(CanExecute = nameof(IsFree))]
    private Task Keep() => Decide(DatabaseEncryption.KeepInterruptedJoin, "Could not open the new database.");

    private async Task Decide(Func<string?> action, string failureText)
    {
        Message = null;
        IsBusy = true;
        string? problem = null;
        var failure = await AttemptAsync(() => Loader.Heavy(() => problem = action()), failureText);
        IsBusy = false;
        Message = failure ?? problem;
        if (!HasMessage) DatabaseEncryption.ContinueAfterMissing();
    }

    [RelayCommand]
    private static Task OpenFolder() =>
        LauncherService.OpenFolderAsync(null, Directory.Exists(BackupService.Folder) ? BackupService.Folder : GlobalConfig.appFolder);
}
