using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Administration › Maintenance: the health check (ADM.13: integrity, size growth, orphan files, last backup, free disk, sync
/// lag, errors in 7 days, each with its fix) and the recent errors from the log with Copy for Support (ADM.14).
/// </summary>
public partial class AdminViewModel
{
    /// <summary>How far back Recent Errors reads the log, and how many it lists.</summary>
    internal const int RecentErrorDays = 7, RecentErrorCount = 50;

    public BulkObservableCollection<HealthLine> HealthLines { get; } = new();

    public BulkObservableCollection<LogError> RecentErrors { get; } = new();

    public bool HasNoRecentErrors => RecentErrors.Count == 0;

    /// <summary>"Checked 09:14" after the health check is read.</summary>
    [ObservableProperty] private string _healthCheckedText = string.Empty;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(CheckHealthNowCommand))]
    private bool _isCheckingHealth;

    [ObservableProperty] private LogError? _selectedError;

    // The integrity finding of the last Check Now this visit; before one, the start-up check's.
    private string? _checkedIntegrity;
    private bool _checkedThisVisit;

    /// <summary>The health facts and the recent errors (read off the UI thread with the Maintenance tab).</summary>
    private static (HealthFacts Facts, List<LogError> Errors) ReadHealth(bool checkIntegrityNow, bool checkedBefore, string? checkedIntegrity)
    {
        var integrity = checkIntegrityNow ? HealthCheck.CheckIntegrityNow()
            : checkedBefore ? checkedIntegrity : StartupTasks.IntegrityProblem;
        var now = DateTime.Now;
        var syncSetUp = Services.Sync.AppSyncSetup.IsSetUpFor(GlobalConfig.currentUser, GlobalConfig.ConnectionString);
        return (HealthCheck.Read(integrityChecked: true, integrity, syncSetUp, now),
            LogReader.RecentErrors(now.AddDays(-RecentErrorDays), RecentErrorCount));
    }

    private void ApplyHealth(HealthFacts facts, List<LogError> errors)
    {
        HealthLines.ReplaceAll(HealthCheck.Lines(facts, DateTime.Now));
        RecentErrors.ReplaceAll(errors);
        OnPropertyChanged(nameof(HasNoRecentErrors));
        HealthCheckedText = "Checked " + DateTime.Now.ToString("t", System.Globalization.CultureInfo.CurrentCulture);
    }

    private bool CanCheckHealthNow => !IsCheckingHealth;

    /// <summary>Check Now: runs the integrity check again and reads every line and the recent errors.</summary>
    [RelayCommand(CanExecute = nameof(CanCheckHealthNow))]
    internal async Task CheckHealthNow()
    {
        IsCheckingHealth = true;
        try
        {
            await Loading.RunHeavy("the health check", () => ReadHealth(checkIntegrityNow: true, false, null), data =>
            {
                _checkedThisVisit = true;
                _checkedIntegrity = data.Facts.IntegrityProblem;
                ApplyHealth(data.Facts, data.Errors);
            });
        }
        finally
        {
            IsCheckingHealth = false;
        }
    }

    /// <summary>A health line's fix button.</summary>
    [RelayCommand]
    private async Task FixHealth(HealthLine? line)
    {
        switch (line?.Fix)
        {
            case HealthFix.CheckIntegrity:
                await CheckHealthNow();
                break;
            case HealthFix.OpenBackups:
                SelectedTab = BackupsTab;
                break;
            case HealthFix.BackUpNow:
                await BackupNow();
                await CheckHealthNow();
                break;
            case HealthFix.OpenBackupFolder:
                await OpenBackupFolder(null);
                break;
            case HealthFix.OpenReportsFolder:
                if (!await LauncherService.OpenFolderAsync(null, GlobalConfig.assetPath_Reports))
                    NotifyUser("Administration", "The reports folder could not be opened.", success: false);
                break;
            case HealthFix.SyncNow:
                if (MultiUserSync.SyncNowCommand.CanExecute(null)) MultiUserSync.SyncNowCommand.Execute(null);
                else SelectedTab = SyncTab;
                break;
            case HealthFix.OpenSyncTab:
                SelectedTab = SyncTab;
                break;
            case HealthFix.ShowErrors:
                SelectedError = RecentErrors.FirstOrDefault();
                break;
        }
    }

    /// <summary>Copy for Support: the selected error (or, with none selected, every listed one) as it stands in the log.</summary>
    [RelayCommand]
    private async Task CopyErrors(Control? anchor)
    {
        var text = ErrorsText(SelectedError is { } one ? new[] { one } : RecentErrors);
        if (text.Length == 0)
        {
            NotifyUser("Recent errors", "There are no errors to copy.", success: false);
            return;
        }

        var clipboard = TopLevel.GetTopLevel(anchor)?.Clipboard ?? ImageSeriesPicker.MainTopLevel()?.Clipboard;
        if (clipboard is null)
        {
            NotifyUser("Recent errors", "Could not reach the clipboard.", success: false);
            return;
        }

        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text);
        NotifyUser("Recent errors", SelectedError is null ? $"{RecentErrors.Count.Plural("error")} copied for support" : "Error copied for support");
    }

    /// <summary>The errors as they stand in the log, with the Olympus version and the computer first, for a support message.</summary>
    internal static string ErrorsText(IEnumerable<LogError> errors)
    {
        var list = errors.ToList();
        if (list.Count == 0) return string.Empty;
        var text = new StringBuilder();
        text.AppendLine($"Olympus {typeof(AdminViewModel).Assembly.GetName().Version} on {Environment.OSVersion}");
        foreach (var error in list)
        {
            text.AppendLine();
            text.AppendLine(error.FullText);
        }

        return text.ToString();
    }
}
