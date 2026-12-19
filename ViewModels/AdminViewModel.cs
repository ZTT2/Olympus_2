using System;
using System.Collections.Generic;
using System.ComponentModel;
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

/// <summary>
/// Administration (access level 0 only): accounts, the practice's settings, backups and recovery, security (idle lock and the
/// audit trail), multi-user sync and maintenance, as six tabs (ADM-01). Only the accounts are read when the page opens.
/// </summary>
public partial class AdminViewModel : PageViewModel, IDisposable
{
    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    /// <summary>The test-suite upgrade banner (failure, postponed or fallback) with Try Again.</summary>
    public SuiteSeedBannerViewModel SeedBanner { get; } = new();

    /// <summary>Admin › Practice › Practice Notice (Q83).</summary>
    public PracticeNoticeEditorViewModel PracticeNoticeEditor { get; } = new();
    public OnCallRotaEditorViewModel OnCallRotaEditor { get; } = new();

    /// <summary>Administration › Practice › Record Retention (B3.28).</summary>
    public RecordRetentionViewModel RecordRetentionEditor { get; } = new();

    /// <summary>Admin › Backups › Asset backup.</summary>
    public AssetBackupViewModel AssetBackup { get; }

    /// <summary>Admin › Practice Brand (child view model).</summary>
    public PracticeBrandViewModel PracticeBrand { get; }

    /// <summary>Public holidays and the visit forecast (Q14, Q67).</summary>
    public Planning.PlanningSettingsViewModel PlanningSettings { get; }

    /// <summary>Admin › Multi-user Sync (child view model, 3b).</summary>
    public MultiUserSyncViewModel MultiUserSync { get; }

    /// <summary>Administration › Maintenance › Practices on this Computer (Q86).</summary>
    public PracticesOnComputerViewModel PracticesOnComputer { get; }

    /// <summary>The problems that staff reported (Q23).</summary>
    public ProblemReportsViewModel ProblemReports { get; }

    /// <summary>Admin › Permissions (ADM.16): the presets matrix and one physicist account's permissions.</summary>
    public PermissionMatrixViewModel PermissionMatrix { get; }

    public void Dispose()
    {
        PracticeBrand.Dispose();
        MultiUserSync.Dispose();
        AuditTrail.Dispose();
        Filters.Dispose();
        GC.SuppressFinalize(this);
    }

    public AdminViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<UserEditorView, UserEditorViewModel>();
        Dialog.Register<SetPasswordView, SetPasswordViewModel>();
        Dialog.Register<ImportAccountsView, ImportAccountsViewModel>();
        Dialog.Register<InviteClientView, InviteClientViewModel>();
        Dialog.Register<RecoveryKeyView, RecoveryKeyViewModel>();
        Dialog.Register<BackupRecoveryKeyView, BackupRecoveryKeyViewModel>();
        Dialog.Register<RecoverRecordView, RecoverRecordViewModel>();
        Toast = new ToastManager();
        AssetBackup = new AssetBackupViewModel((title, message, success) => NotifyUser(title, message, success), Loading);
        PlanningSettings = new Planning.PlanningSettingsViewModel((title, message, success) => NotifyUser(title, message, success));
        PracticeBrand = new PracticeBrandViewModel((title, message, success) => NotifyUser(title, message, success), Loading);
        MultiUserSync = new MultiUserSyncViewModel((title, message, success) => NotifyUser(title, message, success));
        PermissionMatrix = new PermissionMatrixViewModel((title, message, success) => NotifyUser(title, message, success));
        MultiUserSync.UseConfirm((title, message, action, yes) => Dialog.CreateDialog(title, message)
            .WithPrimaryButton(action, () =>
                {
                    Dialog.Close(true);
                    yes();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show());
        PracticesOnComputer = new PracticesOnComputerViewModel((title, message, success) => NotifyUser(title, message, success),
            (title, message, action, yes) => Dialog.CreateDialog(title, message).WithPrimaryButton(action, yes, DialogButtonStyle.Destructive)
                .WithCancelButton("Cancel").Dismissible().Show(),
            () => PracticeBrandManager.Get().Name);
        ProblemReports = new ProblemReportsViewModel((title, message, action, yes) => Dialog.CreateDialog(title, message)
            .WithPrimaryButton(action, yes, DialogButtonStyle.Destructive).WithCancelButton("Cancel").Dismissible().Show());
        // The protection summary follows the sync status and asset backup runs.
        MultiUserSync.PropertyChanged += OnProtectionSourceChanged;
        AssetBackup.PropertyChanged += OnProtectionSourceChanged;
        CreateTabs();
        CreateAccountFilters();

        UserSource = new FlatTreeDataGridSource<User>(VisibleUsers)
            .WithTextColumn("Username", u => u.Username, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            // Name, title and sites share the width left over and trim; the short columns keep their content width.
            .WithTrimmedText("Name", u => u.DisplayName, TrimmedGridColumns.Share())
            .WithTrimmedText("Title / role", u => TitleAndRole(u), TrimmedGridColumns.Share())
            .WithTemplateColumn<User>("Access", new FuncDataTemplate<User>((u, _) => AccessCell(u)))
            .WithTrimmedText("Sites", u => SitesText(u), TrimmedGridColumns.Share())
            // ADM.06: sorted by the sign-in time itself ("Never" first going up), not by its text.
            .WithTextColumn("Last sign-in", u => u.LastLoginDisplay, o =>
            {
                o.CanUserResize = false;
                o.IsReadOnly = true;
                o.CanUserSortColumn = true;
                o.CompareAscending = (a, b) => CompareLastSignIn(a as User, b as User);
                o.CompareDescending = (a, b) => CompareLastSignIn(b as User, a as User);
            })
            .WithTemplateColumn<User>("State", new FuncDataTemplate<User>((u, _) => StateCell(u)))
            .WithTemplateColumn<User>(string.Empty, new FuncDataTemplate<User>((u, _) => RowActionsCell(u)));
        UserSource.RowSelection!.SelectionChanged += (_, _) => SelectedUser = UserSource.RowSelection?.SelectedItem;

        IsAuthorised = HomeViewModel.CanOpenAdmin;
        if (IsAuthorised) LoadAccounts();
    }

    private void OnProtectionSourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MultiUserSyncViewModel.IsConnected) or nameof(MultiUserSyncViewModel.StatusText)
            or nameof(MultiUserSyncViewModel.HasStatusProblem) or nameof(AssetBackupViewModel.IsAssetBackupRunning)
            or nameof(AssetBackupViewModel.AssetBackupFolder))
            UpdateProtectionTiles();
    }

    /// <summary>ADM.06: earlier sign-ins first; an account that never signed in comes before all of them.</summary>
    internal static int CompareLastSignIn(User? a, User? b) => Nullable.Compare(a?.LastLogin, b?.LastLogin);

    private static string TitleAndRole(User u) =>
        string.Join(" · ", new[] { u.Title, u.Role }.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>False when someone without access level 0 reaches the page; nothing is loaded then.</summary>
    public bool IsAuthorised { get; }

    [ObservableProperty] private string _userSummary = string.Empty;

    // ------------------------------------------------------------- system

    public string DataFolder => GlobalConfig.appFolder;
    public string DatabasePath => GlobalConfig.currentDBPath;
    public string DatabaseLabel => "DATABASE FILE";

    [ObservableProperty] private string _databaseSize = "—";
    [ObservableProperty] private IReadOnlyList<SystemCount> _counts = Array.Empty<SystemCount>();

    /// <summary>F5 and Retry: the accounts and the open tab again; the other tabs are read again when next opened.</summary>
    [RelayCommand]
    public void Refresh()
    {
        if (!IsAuthorised) return;
        LoadAccounts();
        _ = Tabs.RefreshAsync();
    }

    internal static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / (1024.0 * 1024):0.#} MB"
    };

    // ------------------------------------------------------------- system commands

    [RelayCommand]
    private async Task OpenDataFolder(Control? anchor)
    {
        if (!await LauncherService.OpenFolderAsync(anchor, DataFolder))
            NotifyUser("Administration", "The data folder could not be opened.", success: false);
    }

    /// <summary>Copies the live database to a file you choose, using SQLite's online backup (safe while in use).</summary>
    [RelayCommand]
    private async Task BackupDatabase(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Back up the Olympus database",
            SuggestedFileName = DefaultBackupName(DateTime.Now),
            DefaultExtension = "db",
            FileTypeChoices = new[] { new FilePickerFileType("SQLite database") { Patterns = new[] { "*.db" } } }
        });
        if (file?.TryGetLocalPath() is not { } path) return;

        _ = Try("Administration", () => BackupTo(path), $"Database backed up to {System.IO.Path.GetFileName(path)}", "Backup failed.");
    }

    // ------------------------------------------------------------- test intervals

    /// <summary>Each modality's standard test interval (a unit can override it in the unit editor).</summary>
    public BulkObservableCollection<ModalityIntervalRow> Intervals { get; } = new();

    /// <summary>A changed interval is saved at once, with Undo (ADM-08): "CT interval: 12 → 14 months".</summary>
    private bool OnIntervalChanged(ModalityIntervalRow row, int was, int months) =>
        DoWithUndo("Test intervals", $"{row.Modality} interval: {was} → {months.Plural("month")}",
            () => TestSchedule.SetInterval(row.Modality, months),
            () => TestSchedule.SetInterval(row.Modality, was),
            () => _ = PracticeContent.ReloadAsync(), "Could not save the interval.");
}
