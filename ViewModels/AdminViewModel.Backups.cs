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
using Olympus_2.Services.Simulation;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class AdminViewModel
{
    // ------------------------------------------------------------- automatic backups and restore

    public BulkObservableCollection<BackupInfo> Backups { get; } = new();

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
            NotifyUser("Backups", "The backup settings could not be saved.", success: false);
        UpdateBackupSummary();
    }

    /// <summary>Reads the Backups folder again (after a backup, or a restore that did not happen).</summary>
    private Task LoadBackups() => BackupsContent.ReloadAsync();

    /// <summary>Shows the backup settings, the asset backup and <paramref name="backups"/> (the Backups tab's content).</summary>
    private void ApplyBackups(IReadOnlyList<BackupInfo> backups)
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
        AssetBackup.Load();

        var selected = SelectedBackup?.Path;
        Backups.ReplaceAll(backups);
        SelectedBackup = Backups.FirstOrDefault(b => b.Path == selected);
        OnPropertyChanged(nameof(HasBackups));
        OnPropertyChanged(nameof(HasPlainCopies));
        OnPropertyChanged(nameof(PlainCopiesText));

        // The check runs after the first frame, so it may have finished since the page opened.
        OnPropertyChanged(nameof(IntegrityWarning));
        OnPropertyChanged(nameof(HasIntegrityWarning));
        UpdateBackupSummary();
        // The Sync tile needs the sync settings: read them once, as the Multi-user Sync tab does.
        _ = SyncContent.EnsureLoadedAsync();
        UpdateProtectionTiles();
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

    /// <summary>Shows the recovery key (D148) after the administrator's password: Copy and Save to File.</summary>
    [RelayCommand]
    private void ShowRecoveryKey()
    {
        if (DatabaseEncryption.IsLocked || GlobalConfig.databaseKey is null)
        {
            NotifyUser("Recovery key", "The database is not encrypted, so there is no recovery key.", success: false);
            return;
        }
        Dialog.CreateDialog(RecoveryKeyViewModel.ForAdministrator(Dialog)).Dismissible().Show();
    }

    /// <summary>A manual backup in the Backups folder (kept until deleted by hand).</summary>
    [RelayCommand]
    private async Task BackupNow()
    {
        BackupInfo? backup = null;
        if (!Try("Backups", () => backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now),
                failure: "Backup failed."))
            return;

        await LoadBackups();
        SelectedBackup = Backups.FirstOrDefault(b => b.Path == backup!.Path);
        NotifyUser("Backups", $"Database backed up ({backup!.FileName})");
    }

    [RelayCommand]
    private void RestoreSelectedBackup()
    {
        if (SelectedBackup is { } backup)
            ConfirmRestore(backup.Path, $"the {backup.Kind.ToLower(CultureInfo.CurrentCulture)} backup from {backup.CreatedDisplay} ({backup.SizeDisplay})", backup.Created);
    }

    /// <summary>
    /// Recover a Record… (ADM.19): one site, unit or test from a backup in the Backups folder (the selected one first),
    /// compared side by side with the current record before anything is restored.
    /// </summary>
    [RelayCommand]
    private void RecoverRecord()
    {
        if (Backups.Count == 0)
        {
            NotifyUser("Recover a Record", "There is no backup in the Backups folder yet. Back up the database first.", success: false);
            return;
        }

        var recover = new RecoverRecordViewModel(Dialog, Backups.ToList(), SelectedBackup);
        Dialog.CreateDialog(recover)
            .WithSuccessCallback(done => NotifyUser("Recover a Record", $"{done.Restored.Plural("record")} restored from the backup."))
            .Show();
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
        var info = new FileInfo(path);
        ConfirmRestore(path, $"{info.Name} (saved {info.LastWriteTime.ToString("g", CultureInfo.CurrentCulture)}, {BackupService.FormatSize(info.Length)})",
            info.LastWriteTime);
    }

    private void ConfirmRestore(string path, string description, DateTime madeAt)
    {
        var check = BackupService.Validate(path);
        if (check.NeedsRecoveryKey)
        {
            // Another computer's backup (D148): its recovery key opens it, then the usual question.
            var ask = new BackupRecoveryKeyViewModel(Dialog, path, description);
            Dialog.CreateDialog(ask)
                .WithSuccessCallback(asked => { if (ask.Key is { } key) _ = AskToRestore(path, description, madeAt, ask.Contents!, key); })
                .Show();
            return;
        }
        if (!check.IsValid)
        {
            NotifyUser("Restore", $"This file can't be restored. {check.Message}", success: false);
            return;
        }

        _ = AskToRestore(path, description, madeAt, check.Message, backupKey: null);
    }

    /// <summary>
    /// The restore question (ADM-07): names the backup, counts from the audit trail what changed since it was made (read off
    /// the UI thread), and repeats that a safety copy is made and everyone is signed out.
    /// </summary>
    internal async Task AskToRestore(string path, string description, DateTime madeAt, string contents, DatabaseKey? backupKey)
    {
        var lost = await Task.Run(() =>
        {
            try { return LostChanges(Models.Audit.AuditTrail.ChangedSince(madeAt.ToUniversalTime())); }
            catch (Microsoft.Data.Sqlite.SqliteException e)
            {
                LogService.Warn("Restore: the audit trail could not be read", e);
                return "Changes made since that backup will be lost (the audit trail could not be read to count them).";
            }
        });
        RestoreQuestion = $"Olympus will replace the current database with {description}, which holds {contents}. {lost} " +
                          "A copy of the current database is saved in the Backups folder first, so this can be undone. " +
                          "Everyone is signed out afterwards.";
        Dialog.CreateDialog("Restore the database?", RestoreQuestion)
            .WithPrimaryButton("Restore", () =>
                {
                    Dialog.Close(true);
                    _ = RestoreNow(path, backupKey);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>The last restore question asked (ADM-07), kept for tests.</summary>
    [ObservableProperty] private string? _restoreQuestion;

    /// <summary>True while a restore waits for the simulation jobs to stop ("Stopping the simulation…" is shown).</summary>
    [ObservableProperty] private bool _isStoppingSimulation;

    /// <summary>
    /// Restores <paramref name="path"/>. While a simulation job exists it first cancels the jobs and waits off the UI thread
    /// (<see cref="Loader.Heavy{T}"/>) with "Stopping the simulation…" shown; a job that is still running then refuses the
    /// restore (<see cref="SimulationJobs.StillStoppingMessage"/>). A second restore while one waits does nothing.
    /// </summary>
    internal async Task RestoreNow(string path, DatabaseKey? backupKey = null)
    {
        if (IsStoppingSimulation) return;
        if (SimulationJobs.Jobs.Count > 0)
        {
            IsStoppingSimulation = true;
            NotifyUser("Restore", SimulationJobs.StoppingMessage, success: false);
            bool stopped;
            try
            {
                stopped = await Loader.Heavy(SimulationJobs.CancelAllAndWait);
            }
            finally
            {
                IsStoppingSimulation = false;
            }

            if (!stopped)
            {
                NotifyUser("Restore", SimulationJobs.StillStoppingMessage, success: false);
                await LoadBackups();
                return;
            }
        }

        // Signs out (MainViewModel listens for DatabaseRestored), which closes this page. The jobs have stopped, so the
        // restore's own wait for them (BackupService.DatabaseRestoring) returns at once.
        if (!Try("Restore", () => BackupService.Restore(path, DateTime.Now, backupKey), failure: "Restore failed."))
            await LoadBackups();
    }

    [RelayCommand]
    private async Task OpenBackupFolder(Control? anchor)
    {
        Directory.CreateDirectory(BackupFolder);
        if (!await LauncherService.OpenFolderAsync(anchor, BackupFolder))
            NotifyUser("Backups", "The backup folder could not be opened.", success: false);
    }

    [RelayCommand]
    private async Task OpenLogFolder(Control? anchor)
    {
        Directory.CreateDirectory(LogFolder);
        if (!await LauncherService.OpenFolderAsync(anchor, LogFolder))
            NotifyUser("Administration", "The log folder could not be opened.", success: false);
    }

    // ------------------------------------------------------------- pilot copy (D236)

    /// <summary>"Olympus pilot copy 2026-12-11.db".</summary>
    internal static string PilotCopyName(DateTime now) => $"Olympus pilot copy {now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.db";

    /// <summary>
    /// *Save Pilot Copy…*: a copy of this database without dose reports for the sync pilot (<see cref="PilotCopy"/>), to a
    /// file you choose. This database is not changed.
    /// </summary>
    [RelayCommand]
    private async Task SavePilotCopy(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save a pilot copy of the Olympus database",
            SuggestedFileName = PilotCopyName(DateTime.Now),
            DefaultExtension = "db",
            FileTypeChoices = new[] { new FilePickerFileType("SQLite database") { Patterns = new[] { "*.db" } } }
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        await SavePilotCopyTo(path);
    }

    /// <summary>Writes the pilot copy off the UI thread and says how many dose reports it left out.</summary>
    internal async Task SavePilotCopyTo(string path)
    {
        var problem = await AttemptAsync(async () =>
        {
            var removed = await Task.Run(() => PilotCopy.Write(path));
            var left = removed.ArtifactSeries == 0 ? removed.DoseReports.Plural("dose report") : $"{removed.DoseReports.Plural("dose report")} and {removed.ArtifactSeries.Plural("artifact series", "artifact series")}";
            NotifyUser("Pilot copy", $"Saved {Path.GetFileName(path)} without its {left}. Restore it on the pilot computer with the recovery key.");
        }, "The pilot copy could not be saved.");
        if (problem is not null) NotifyUser("Pilot copy", problem, success: false);
    }
}
