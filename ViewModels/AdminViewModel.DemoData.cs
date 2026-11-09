using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class AdminViewModel
{
    // ------------------------------------------------------------- demonstration data

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanChangeDemoData))]
    private bool _isWorkingOnDemoData;

    public bool CanChangeDemoData => !IsWorkingOnDemoData;

    /// <summary>Adds made-up units with test history at the Prov Test site (see <see cref="DemoDataService"/>).</summary>
    [RelayCommand]
    private async Task AddDemoData()
    {
        IsWorkingOnDemoData = true;
        try
        {
            // Attempt runs on the thread pool with the work, as Task.Run did; the toast and the reload stay on this thread.
            DemoDataResult? result = null;
            var failure = await Task.Run(() => Attempt(() => result = DemoDataService.Add(), "Could not add the demonstration data."));
            if (failure is not null)
            {
                NotifyUser("Demonstration data", failure, success: false);
                return;
            }

            NotifyUser("Demonstration data", result!.Message, success: result.Units > 0);
            LoadSystemInfo();
        }
        finally
        {
            IsWorkingOnDemoData = false;
        }
    }

    [RelayCommand]
    private void RemoveDemoData()
    {
        Dialog.CreateDialog("Remove the demonstration data?",
                $"Units whose serial number starts with {DemoDataService.SerialPrefix} (with their tests, image series, QC, follow-ups " +
                "and shielding designs), and the reference models, test instruments, dosimetry reports, site contacts and calendar " +
                "tasks added with them will be permanently removed. Nothing else is changed.")
            .WithPrimaryButton("Remove", () =>
                {
                    Dialog.Close(true);
                    _ = RemoveDemoDataNow();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private async Task RemoveDemoDataNow()
    {
        IsWorkingOnDemoData = true;
        try
        {
            DemoDataResult? result = null;
            var failure = await Task.Run(() => Attempt(() => result = DemoDataService.Remove(), "Could not remove the demonstration data."));
            if (failure is not null)
            {
                NotifyUser("Demonstration data", failure, success: false);
                return;
            }

            NotifyUser("Demonstration data", result!.Message);
            LoadSystemInfo();
        }
        finally
        {
            IsWorkingOnDemoData = false;
        }
    }

    internal static string DefaultBackupName(DateTime now) =>
        $"Olympus backup {now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture)}.db";

    /// <summary>Writes a consistent copy of the current database to <paramref name="path"/> (replacing it).</summary>
    public static void BackupTo(string path) => BackupService.BackupTo(path);

    // The other Admin partial files (AssetBackup, PracticeBrand) still call Notify; they are another task's.
    private void Notify(string title, string message, bool success = true) => NotifyUser(title, message, success);
}
