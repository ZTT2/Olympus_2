using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// *Sync by file* (B5.25): for a site that never reaches the sync service. *Make Sync File…* saves this computer's pending changes
/// since the last file (password locked); *Apply Sync File…* applies one made on another computer of the same practice, through the
/// same code as a pull from the service (<see cref="OfflineSyncFile"/>).
/// </summary>
public sealed partial class MultiUserSyncViewModel
{
    private static readonly FilePickerFileType SyncFileType = new("Olympus sync file") { Patterns = ["*.olysync"] };

    /// <summary>The password that locks (or opens) the file; never saved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MakeSyncFileCommand), nameof(ApplySyncFileCommand))]
    private string _filePassword = string.Empty;

    /// <summary>Make a file of everything pending, not only what changed since the last file.</summary>
    [ObservableProperty] private bool _fileEverything;

    /// <summary>What the last file did, under the buttons.</summary>
    [ObservableProperty] private string? _fileResult;

    private bool CanUseFile => IsConnected && !IsBusy && FilePassword.Length > 0 && _user() is { } user && OfflineSyncFile.IsStaff(user.AccessLevel ?? -1);

    [RelayCommand(CanExecute = nameof(CanUseFile))]
    private async Task MakeSyncFile(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage || _user() is not { Username: { } account } user) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save a sync file", SuggestedFileName = OfflineSyncFile.SuggestedName(DateTime.Now), DefaultExtension = "olysync", FileTypeChoices = [SyncFileType]
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        await MakeSyncFileAt(path, account, user.AccessLevel ?? -1);
    }

    internal async Task MakeSyncFileAt(string path, string account, int accessLevel)
    {
        IsBusy = true;
        try
        {
            var (cs, assets, password, everything) = (_connectionString(), _assetsRoot(), FilePassword, FileEverything);
            var problem = await AttemptAsync(async () =>
            {
                var made = await Task.Run(() => OfflineSyncFile.Export(cs, assets, account, accessLevel, password, everything));
                await File.WriteAllBytesAsync(path, made.Bytes);
                FileResult = $"Saved {made.Changes} {(made.Changes == 1 ? "change" : "changes")} to {Path.GetFileName(path)}. Open it on the other computer with the same password.";
                NotifyUser(Title, FileResult);
            }, "The sync file could not be saved.");
            if (problem is not null) FileResult = problem;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseFile))]
    private async Task ApplySyncFile(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Apply a sync file", AllowMultiple = false, FileTypeFilter = [SyncFileType] });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        await ApplySyncFileAt(path);
    }

    /// <summary>
    /// Opens the file, shows what it would do (the maker is what the file says, not verified) and applies it only when the person
    /// confirms: the changes become this account's own edits, which the sync service checks at the next sync.
    /// </summary>
    internal async Task ApplySyncFileAt(string path)
    {
        if (_user() is not { } user) return;
        IsBusy = true;
        try
        {
            var (cs, assets, password) = (_connectionString(), _assetsRoot(), FilePassword);
            try
            {
                var bytes = await File.ReadAllBytesAsync(path);
                var context = OfflineSyncFile.ContextFor(user, cs, assets);
                var preview = await OfflineSyncFile.PreviewAsync(context, bytes, password);
                _confirm("Apply this sync file?", preview.Text + (preview.Notes.Count > 0 ? " " + string.Join("; ", preview.Notes) + "." : string.Empty), "Apply",
                    () => _ = ApplyConfirmedAsync(context, bytes, password, preview));
            }
            catch (SyncFileException e)
            {
                FileResult = e.Message;
                NotifyUser(Title, e.Message, success: false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
            {
                FileResult = UserMessages.For(e, "The sync file could not be read.");
                NotifyUser(Title, FileResult, success: false);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ApplyConfirmedAsync(SyncContext context, byte[] bytes, string password, SyncFilePreview preview)
    {
        IsBusy = true;
        try
        {
            var done = await OfflineSyncFile.ImportAsync(context, bytes, password, preview);
            FileResult = done.Summary + (done.Notes.Count > 0 ? " " + string.Join("; ", done.Notes) + "." : string.Empty);
            NotifyUser(Title, FileResult);
        }
        catch (SyncFileException e)
        {
            FileResult = e.Message;
            NotifyUser(Title, e.Message, success: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            FileResult = UserMessages.For(e, "The sync file could not be applied.");
            NotifyUser(Title, FileResult, success: false);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
