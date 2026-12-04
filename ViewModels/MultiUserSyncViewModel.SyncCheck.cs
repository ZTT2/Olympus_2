using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services.Sync;

namespace Olympus_2.ViewModels;

/// <summary>
/// *Save Sync Check…* (pilot evidence, D236): every record that syncs on this computer, with its payload hash, to a file the
/// user chooses. The pilot compares the files of both laptops and the service's (<c>deploy/pilot.md</c>).
/// </summary>
public sealed partial class MultiUserSyncViewModel
{
    /// <summary>"Sync check Laptop 1 2026-12-11.txt".</summary>
    internal static string SyncCheckFileName(string deviceName, DateTime now)
    {
        var name = string.Join("_", deviceName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
        return $"Sync check {(name.Length == 0 ? "this computer" : name)} {now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.txt";
    }

    private bool CanSaveSyncCheck => IsSyncing && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSaveSyncCheck))]
    private async Task SaveSyncCheck(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the sync check",
            SuggestedFileName = SyncCheckFileName(DeviceName, DateTime.Now),
            DefaultExtension = "txt",
            FileTypeChoices = new[] { new FilePickerFileType("Sync check") { Patterns = new[] { "*.txt" } } }
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        await SaveSyncCheckTo(path);
    }

    /// <summary>Writes the sync check to <paramref name="path"/> off the UI thread and says how many records it lists.</summary>
    internal async Task SaveSyncCheckTo(string path)
    {
        IsBusy = true;
        try
        {
            var cs = _connectionString();
            var assets = _assetsRoot();
            var source = DeviceName;
            var problem = await AttemptAsync(async () =>
            {
                var count = await Task.Run(() => SyncCheckWriter.Save(path, cs, assets, source, DateTimeOffset.UtcNow));
                NotifyUser(Title, $"Saved the sync check of {count.ToString("N0", CultureInfo.CurrentCulture)} records to {Path.GetFileName(path)}.");
            }, "The sync check could not be saved.");
            if (problem is not null) NotifyUser(Title, problem, success: false);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
