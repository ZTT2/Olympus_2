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

/// <summary>
/// Administration (access level 0 only): user accounts and the local database.
/// </summary>
public partial class AdminViewModel : PageViewModel, IDisposable
{
    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    protected override ToastManager? Toasts => Toast;

    /// <summary>The test-suite upgrade banner (failure, postponed or fallback) with Try Again.</summary>
    public SuiteSeedBannerViewModel SeedBanner { get; } = new();

    /// <summary>Admin › Backups › Asset backup.</summary>
    public AssetBackupViewModel AssetBackup { get; }

    /// <summary>Admin › Practice Brand (child view model).</summary>
    public PracticeBrandViewModel PracticeBrand { get; }

    /// <summary>Admin › Multi-user Sync (child view model, 3b).</summary>
    public MultiUserSyncViewModel MultiUserSync { get; }

    public void Dispose()
    {
        PracticeBrand.Dispose();
        MultiUserSync.Dispose();
        GC.SuppressFinalize(this);
    }

    public AdminViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<UserEditorView, UserEditorViewModel>();
        Dialog.Register<SetPasswordView, SetPasswordViewModel>();
        Dialog.Register<RecoveryKeyView, RecoveryKeyViewModel>();
        Dialog.Register<BackupRecoveryKeyView, BackupRecoveryKeyViewModel>();
        Dialog.Register<AuditLogView, AuditLogViewModel>();
        Toast = new ToastManager();
        AssetBackup = new AssetBackupViewModel((title, message, success) => NotifyUser(title, message, success), Loading);
        PracticeBrand = new PracticeBrandViewModel((title, message, success) => NotifyUser(title, message, success), Loading);
        MultiUserSync = new MultiUserSyncViewModel((title, message, success) => NotifyUser(title, message, success));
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

        UserSource = new FlatTreeDataGridSource<User>(VisibleUsers)
            .WithTextColumn("Username", u => u.Username, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Name", u => u.DisplayName, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Title / role", u => TitleAndRole(u), o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Access", u => u.AccessLevelName, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Sites", u => SitesText(u), o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Last sign-in", u => u.LastLoginDisplay, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTemplateColumn<User>("Password", new FuncDataTemplate<User>((u, _) => PasswordCell(u)));
        UserSource.RowSelection!.SelectionChanged += (_, _) => SelectedUser = UserSource.RowSelection?.SelectedItem;

        IsAuthorised = HomeViewModel.CanOpenAdmin;
        if (IsAuthorised)
        {
            Refresh();
            PracticeBrand.Load();
            MultiUserSync.Load();
        }
    }

    private Dictionary<int, int> _clientSiteCounts = new();

    /// <summary>"All sites" for physicists and administrators; the number of assigned sites for clients.</summary>
    private string SitesText(User u)
    {
        if (u.CanUsePhysicistApplications) return "All sites";
        var n = u.UserId is { } id && _clientSiteCounts.TryGetValue(id, out var c) ? c : 0;
        return n switch { 0 => "None assigned", 1 => "1 site", _ => $"{n} sites" };
    }

    private static string TitleAndRole(User u) =>
        string.Join(" · ", new[] { u.Title, u.Role }.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>False when someone without access level 0 reaches the page; nothing is loaded then.</summary>
    public bool IsAuthorised { get; }

    // ------------------------------------------------------------- users

    public BulkObservableCollection<User> Users { get; } = new();

    /// <summary>The accounts that match <see cref="UserFilter"/>; the accounts grid shows these.</summary>
    public BulkObservableCollection<User> VisibleUsers { get; } = new();

    [ObservableProperty] private string? _userFilter;

    partial void OnUserFilterChanged(string? value) => ApplyUserFilter();

    private void ApplyUserFilter()
    {
        var selected = SelectedUser;
        var filter = UserFilter?.Trim();
        VisibleUsers.ReplaceAll(Users.Where(u => string.IsNullOrEmpty(filter) || UserMatches(u, filter)));

        Select(selected);
    }

    private static bool UserMatches(User u, string filter) =>
        new[] { u.Username, u.DisplayName, TitleAndRole(u), u.AccessLevelName }
            .Any(t => t.ContainsText(filter, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>"Must change" badge for an account whose password is a default or temporary one.</summary>
    private static Control PasswordCell(User? user)
    {
        if (user?.PasswordResetRequired != true) return new TextBlock();
        var badge = new Border
        {
            Classes = { "StatusBadge", "Warning" },
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Child = new TextBlock { Text = "Must change" }
        };
        ToolTip.SetTip(badge, "This account uses a default or temporary password and must choose a new one at the next sign-in.");
        return badge;
    }
    public FlatTreeDataGridSource<User> UserSource { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedUser), nameof(CanDeleteSelected), nameof(SelectedIsYou))]
    private User? _selectedUser;

    public bool HasSelectedUser => SelectedUser is not null;
    public bool SelectedIsYou => SelectedUser?.UserId is { } id && id == GlobalConfig.currentUser?.UserId;
    public bool CanDeleteSelected => HasSelectedUser && !SelectedIsYou;

    [ObservableProperty] private string _userSummary = string.Empty;

    // ------------------------------------------------------------- system

    public string DataFolder => GlobalConfig.appFolder;
    public string DatabasePath => GlobalConfig.currentDBPath;
    public string DatabaseLabel => "DATABASE FILE";

    [ObservableProperty] private string _databaseSize = "—";
    [ObservableProperty] private IReadOnlyList<SystemCount> _counts = Array.Empty<SystemCount>();

    [RelayCommand]
    public void Refresh()
    {
        if (!IsAuthorised) return;
        LoadAccounts();
        LoadSystemInfo();
        LoadBackups();
        LoadIntervals();
        LoadNotificationLevels();
        LoadIdleLock();
    }

    private void LoadAccounts()
    {
        _ = Loading.Run("the accounts",
            () => (Users: UserManager.GetUsers(), SiteCounts: ClientAccess.CountSitesByUser()),
            data =>
            {
                var selectedId = SelectedUser?.UserId;
                _clientSiteCounts = data.SiteCounts;
                Users.ReplaceAll(data.Users);
                var admins = Users.Count(u => u.IsAdministrator);
                UserSummary = $"{Users.Count.Plural("account")} · {admins.Plural("administrator")}";
                ApplyUserFilter();
                Select(Users.FirstOrDefault(u => u.UserId == selectedId));
            });
    }

    private void LoadSystemInfo()
    {
        var databasePath = DatabasePath;
        _ = Loading.Run("the database information",
            () =>
            {
                var info = new FileInfo(databasePath);
                var size = info.Exists ? FormatSize(info.Length) : "Not created yet";
                var counts = new List<SystemCount>();
                foreach (var (label, table) in new[]
                         {
                             ("Sites", "Sites"), ("Units", "Units"), ("Shielding designs", "ShieldingDesigns"),
                             ("Reference models", "ReferenceUnitModels"), ("Resources", "Resources"), ("Test sessions", "TestSessions"),
                             ("User accounts", "Users")
                         })
                    counts.Add(new SystemCount(label, CountRows(table)));
                return (Size: size, Counts: counts);
            },
            info =>
            {
                DatabaseSize = info.Size;
                Counts = info.Counts;
            });
    }

    // "—" when the table isn't there yet or can't be counted right now (busy or damaged), so one table never hides the rest.
    private static string CountRows(string table) =>
        Db.TryCountRows(table, out var count) ? count.ToString("N0", CultureInfo.CurrentCulture) : "—";

    internal static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / (1024.0 * 1024):0.#} MB"
    };

    private void Select(User? user)
    {
        if (user is null) return;
        _ = Attempt(() =>
        {
            for (var i = 0; i < UserSource.Rows.Count; i++)
            {
                if (!ReferenceEquals(UserSource.Rows[i].Model, user)) continue;
                UserSource.RowSelection!.SelectedIndex = new Avalonia.Controls.IndexPath(i);
                return;
            }
        }, "Could not select the account.");
    }

    // ------------------------------------------------------------- user commands

    [RelayCommand]
    private void AddUser() => OpenEditor(null);

    [RelayCommand]
    private void EditUser()
    {
        if (SelectedUser is { } u) OpenEditor(u);
    }

    private void OpenEditor(User? existing)
    {
        var editor = new UserEditorViewModel(Dialog, existing);
        Dialog.CreateDialog(editor)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                Refresh();
                if (editor.Result is { } saved) Select(Users.FirstOrDefault(u => u.UserId == saved.UserId));
                NotifyUser("Administration", existing is null ? "Account created" : "Account saved");
                // Editing your own account changes the name shown in the sidebar.
                if (editor.Result?.UserId is { } id && id == GlobalConfig.currentUser?.UserId)
                    UserAuthentication.NotifyCurrentUserUpdated();
            })
            .Show();
    }

    [RelayCommand]
    private void ResetPassword()
    {
        if (SelectedUser is not { } user) return;
        var vm = new SetPasswordViewModel(Dialog, user);
        Dialog.CreateDialog(vm)
            .Dismissible()
            .WithSuccessCallback(_ => NotifyUser("Administration", $"Password changed for {user.Username}"))
            .Show();
    }

    [RelayCommand]
    private void DeleteUser()
    {
        if (SelectedUser is not { } user) return;
        Dialog.CreateDialog($"Delete the account \"{user.Username}\"?",
                $"{user.DisplayName} will no longer be able to sign in. Their shielding designs and other records are kept.")
            .WithPrimaryButton("Delete", () =>
                {
                    if (Try("Administration", () => UserManager.DeleteUser(user.UserId, GlobalConfig.currentUser?.UserId),
                            "Account deleted", "Could not delete the account."))
                        Refresh();

                    Dialog.Close(true);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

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

        _ = Try("Administration", () => BackupTo(path), $"Database backed up to {Path.GetFileName(path)}", "Backup failed.");
    }

    // ------------------------------------------------------------- test intervals

    /// <summary>Each modality's standard test interval (a unit can override it in the unit editor).</summary>
    public BulkObservableCollection<ModalityIntervalRow> Intervals { get; } = new();

    private void LoadIntervals()
    {
        _ = Loading.Run("the test intervals", () => TestSchedule.GetIntervals(),
            intervals => Intervals.ReplaceAll(intervals.OrderBy(i => Array.IndexOf(Modalities.All, i.Key))
                .Select(i => new ModalityIntervalRow(i.Key, i.Value, OnIntervalChanged))));
    }

    private void OnIntervalChanged(ModalityIntervalRow row, int months)
    {
        _ = Try("Test intervals", () => TestSchedule.SetInterval(row.Modality, months),
            $"{row.Modality}: {TestSchedule.IntervalText(months).ToLower(CultureInfo.CurrentCulture)}", "Could not save the interval.");
    }
}
