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
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class AdminViewModel
{
    // ------------------------------------------------------------- automatic backups and restore

    public ObservableCollection<BackupInfo> Backups { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedBackup))]
    private BackupInfo? _selectedBackup;

    public bool HasSelectedBackup => SelectedBackup is not null;
    public bool HasBackups => Backups.Count > 0;
    public string BackupFolder => BackupService.Folder;
    public string LogFolder => LogService.Folder;

    [ObservableProperty] private string _backupSummary = string.Empty;

    /// <summary>The warning shown when the integrity check after start-up found damage, or null.</summary>
    public string? IntegrityWarning => StartupTasks.IntegrityProblem is { } problem
        ? $"The database failed its integrity check when Olympus started ({problem}). Restore it from a backup if the data looks wrong."
        : null;

    public bool HasIntegrityWarning => StartupTasks.IntegrityProblem is not null;

    public IReadOnlyList<int> KeepCountOptions { get; } = new[] { 5, 10, 20, 30, 60, 90 };
    public IReadOnlyList<int> IntervalOptions { get; } = new[] { 4, 8, 12, 24, 48, 168 };

    private bool _loadingBackupSettings;

    [ObservableProperty] private bool _automaticBackups = BackupService.Settings.AutomaticBackups;
    [ObservableProperty] private bool _backupOnExit = BackupService.Settings.BackupOnExit;
    [ObservableProperty] private int _keepCount = BackupService.Settings.KeepCount;
    [ObservableProperty] private int _intervalHours = BackupService.Settings.IntervalHours;

    partial void OnAutomaticBackupsChanged(bool value) => SaveBackupSettings();
    partial void OnBackupOnExitChanged(bool value) => SaveBackupSettings();
    partial void OnKeepCountChanged(int value) => SaveBackupSettings();
    partial void OnIntervalHoursChanged(int value) => SaveBackupSettings();

    private void SaveBackupSettings()
    {
        if (_loadingBackupSettings) return;
        var settings = BackupService.Settings;
        settings.AutomaticBackups = AutomaticBackups;
        settings.BackupOnExit = BackupOnExit;
        settings.KeepCount = KeepCount;
        settings.IntervalHours = IntervalHours;
        if (!BackupService.SaveSettings())
            Notify("Backups", "The backup settings could not be saved.", success: false);
        UpdateBackupSummary();
    }

    private void LoadBackups()
    {
        _loadingBackupSettings = true;
        try
        {
            var settings = BackupService.Settings;
            AutomaticBackups = settings.AutomaticBackups;
            BackupOnExit = settings.BackupOnExit;
            KeepCount = KeepCountOptions.Contains(settings.KeepCount) ? settings.KeepCount : 10;
            IntervalHours = IntervalOptions.Contains(settings.IntervalHours) ? settings.IntervalHours : 24;
        }
        finally
        {
            _loadingBackupSettings = false;
        }
        LoadAssetBackup();

        var selected = SelectedBackup?.Path;
        Backups.Clear();
        try
        {
            foreach (var backup in BackupService.GetBackups()) Backups.Add(backup);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not list backups: {e.Message}");
        }

        SelectedBackup = Backups.FirstOrDefault(b => b.Path == selected);
        OnPropertyChanged(nameof(HasBackups));
        // The check runs after the first frame, so it may have finished since the page opened.
        OnPropertyChanged(nameof(IntegrityWarning));
        OnPropertyChanged(nameof(HasIntegrityWarning));
        UpdateBackupSummary();
    }

    private void UpdateBackupSummary()
    {
        var last = Backups.FirstOrDefault(b => b.IsAutomatic);
        BackupSummary = !AutomaticBackups
            ? "Automatic backups are off."
            : last is null
                ? "No automatic backup yet: one is made the next time Olympus starts."
                : $"Last automatic backup {last.CreatedDisplay} · the newest {KeepCount} are kept";
    }

    /// <summary>A manual backup in the Backups folder (kept until deleted by hand).</summary>
    [RelayCommand]
    private void BackupNow()
    {
        try
        {
            var backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now);
            LoadBackups();
            SelectedBackup = Backups.FirstOrDefault(b => b.Path == backup.Path);
            Notify("Backups", $"Database backed up ({backup.FileName})");
        }
        catch (Exception e)
        {
            Notify("Backups", $"Backup failed: {e.Message}", success: false);
        }
    }

    [RelayCommand]
    private void RestoreSelectedBackup()
    {
        if (SelectedBackup is { } backup) ConfirmRestore(backup.Path, $"the backup from {backup.CreatedDisplay}");
    }

    /// <summary>Restores a database file chosen anywhere (for example a backup copied from another computer).</summary>
    [RelayCommand]
    private async Task RestoreFromFile(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Restore the Olympus database from a backup",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("SQLite database") { Patterns = new[] { "*.db" } } }
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        ConfirmRestore(path, Path.GetFileName(path));
    }

    private void ConfirmRestore(string path, string description)
    {
        var check = BackupService.Validate(path);
        if (!check.IsValid)
        {
            Notify("Restore", $"This file can't be restored. {check.Message}", success: false);
            return;
        }

        Dialog.CreateDialog("Restore the database?",
                $"Olympus will replace the current database with {description} ({check.Message}). Changes made since that " +
                "backup will be lost. A copy of the current database is saved in the Backups folder first, so this can be " +
                "undone. Everyone is signed out afterwards.")
            .WithPrimaryButton("Restore", () =>
                {
                    Dialog.Close(true);
                    try
                    {
                        // Signs out (MainViewModel listens for DatabaseRestored), which closes this page.
                        BackupService.Restore(path, DateTime.Now);
                    }
                    catch (Exception e)
                    {
                        LogService.Error("Restore failed", e);
                        Notify("Restore", $"Restore failed: {e.Message}", success: false);
                        LoadBackups();
                    }
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    [RelayCommand]
    private async Task OpenBackupFolder(Control? anchor)
    {
        Directory.CreateDirectory(BackupFolder);
        if (!await LauncherService.OpenFolderAsync(anchor, BackupFolder))
            Notify("Backups", "The backup folder could not be opened.", success: false);
    }

    /// <summary>Shows the audit trail: every recorded change to units, tests, results, contacts, QC and accounts.</summary>
    [RelayCommand]
    private void ShowAuditTrail() => Dialog.CreateDialog(new AuditLogViewModel(Dialog)).Dismissible().Show();

    [RelayCommand]
    private async Task OpenLogFolder(Control? anchor)
    {
        Directory.CreateDirectory(LogFolder);
        if (!await LauncherService.OpenFolderAsync(anchor, LogFolder))
            Notify("Administration", "The log folder could not be opened.", success: false);
    }
}
