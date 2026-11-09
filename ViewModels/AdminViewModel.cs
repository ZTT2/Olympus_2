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

/// <summary>
/// Administration (access level 0 only): user accounts and the local database.
/// </summary>
public partial class AdminViewModel : PageViewModel
{
    [ObservableProperty] private DialogManager _dialog;
    [ObservableProperty] private ToastManager _toast;

    public AdminViewModel()
    {
        Dialog = new DialogManager();
        Dialog.Register<UserEditorView, UserEditorViewModel>();
        Dialog.Register<SetPasswordView, SetPasswordViewModel>();
        Dialog.Register<AuditLogView, AuditLogViewModel>();
        Toast = new ToastManager();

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
            LoadPracticeBrand();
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

    public ObservableCollection<User> Users { get; } = new();

    /// <summary>The accounts that match <see cref="UserFilter"/>; the accounts grid shows these.</summary>
    public ObservableCollection<User> VisibleUsers { get; } = new();

    [ObservableProperty] private string? _userFilter;

    partial void OnUserFilterChanged(string? value) => ApplyUserFilter();

    private void ApplyUserFilter()
    {
        var selected = SelectedUser;
        var filter = UserFilter?.Trim();
        VisibleUsers.Clear();
        foreach (var u in Users)
        {
            if (string.IsNullOrEmpty(filter) || UserMatches(u, filter)) VisibleUsers.Add(u);
        }

        Select(selected);
    }

    private static bool UserMatches(User u, string filter) =>
        new[] { u.Username, u.DisplayName, TitleAndRole(u), u.AccessLevelName }
            .Any(t => t?.Contains(filter, StringComparison.CurrentCultureIgnoreCase) == true);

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
    public string AppState => GlobalConfig.appState == "Prod" ? "Production database" : "Test database";
    public string AppStateLabel => AppState.ToUpperInvariant();

    [ObservableProperty] private string _databaseSize = "—";
    [ObservableProperty] private IReadOnlyList<SystemCount> _counts = Array.Empty<SystemCount>();

    [RelayCommand]
    public void Refresh()
    {
        if (!IsAuthorised) return;
        var selectedId = SelectedUser?.UserId;
        try
        {
            _clientSiteCounts = new ClientAccess().CountSitesByUser();
            Users.Clear();
            foreach (var u in new UserManager().GetUsers()) Users.Add(u);
        }
        catch (Exception e)
        {
            Notify("Administration", $"Could not load accounts: {e.Message}", success: false);
        }

        var admins = Users.Count(u => u.IsAdministrator);
        UserSummary = $"{Users.Count} account{(Users.Count == 1 ? "" : "s")} · {admins} administrator{(admins == 1 ? "" : "s")}";
        ApplyUserFilter();
        Select(Users.FirstOrDefault(u => u.UserId == selectedId));
        LoadSystemInfo();
        LoadBackups();
        LoadIntervals();
    }

    private void LoadSystemInfo()
    {
        try
        {
            var info = new FileInfo(DatabasePath);
            DatabaseSize = info.Exists ? FormatSize(info.Length) : "Not created yet";
        }
        catch (Exception)
        {
            DatabaseSize = "—";
        }

        var counts = new List<SystemCount>();
        try
        {
            using var connection = new SqliteConnection(GlobalConfig.ConnectionString);
            connection.Open();
            foreach (var (label, table) in new[]
                     {
                         ("Sites", "Sites"), ("Units", "Units"), ("Shielding designs", "ShieldingDesigns"),
                         ("Reference unit models", "ReferenceUnitModels"), ("Resources", "Resources"), ("Test sessions", "TestSessions"),
                         ("User accounts", "Users")
                     })
                counts.Add(new SystemCount(label, CountRows(connection, table)));
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not read database counts: {e.Message}");
        }

        Counts = counts;
    }

    private static string CountRows(SqliteConnection connection, string table)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM \"{table}\"";
            return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture).ToString("N0", CultureInfo.CurrentCulture);
        }
        catch (SqliteException)
        {
            return "—"; // table not created on this database yet
        }
    }

    internal static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / (1024.0 * 1024):0.#} MB"
    };

    private void Select(User? user)
    {
        if (user is null) return;
        try
        {
            for (var i = 0; i < UserSource.Rows.Count; i++)
            {
                if (!ReferenceEquals(UserSource.Rows[i].Model, user)) continue;
                UserSource.RowSelection!.SelectedIndex = new Avalonia.Controls.IndexPath(i);
                return;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not select the account: {e.Message}");
        }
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
                Notify("Administration", existing is null ? "Account created" : "Account saved");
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
            .WithSuccessCallback(_ => Notify("Administration", $"Password changed for {user.Username}"))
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
                    try
                    {
                        new UserManager().DeleteUser(user.UserId, GlobalConfig.currentUser?.UserId);
                        Refresh();
                        Notify("Administration", "Account deleted");
                    }
                    catch (Exception e)
                    {
                        Notify("Administration", e.Message, success: false);
                    }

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
            Notify("Administration", "The data folder could not be opened.", success: false);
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

        try
        {
            BackupTo(path);
            Notify("Administration", $"Database backed up to {Path.GetFileName(path)}");
        }
        catch (Exception e)
        {
            Notify("Administration", $"Backup failed: {e.Message}", success: false);
        }
    }

    // ------------------------------------------------------------- test intervals

    /// <summary>Each modality's standard test interval (a unit can override it in the unit editor).</summary>
    public ObservableCollection<ModalityIntervalRow> Intervals { get; } = new();

    private void LoadIntervals()
    {
        Intervals.Clear();
        try
        {
            foreach (var (modality, months) in TestSchedule.GetIntervals().OrderBy(i => Array.IndexOf(Modalities.All, i.Key)))
                Intervals.Add(new ModalityIntervalRow(modality, months, OnIntervalChanged));
        }
        catch (Exception e)
        {
            Notify("Test intervals", $"Could not load the test intervals: {e.Message}", success: false);
        }
    }

    private void OnIntervalChanged(ModalityIntervalRow row, int months)
    {
        try
        {
            TestSchedule.SetInterval(row.Modality, months);
            Notify("Test intervals", $"{row.Modality}: {TestSchedule.IntervalText(months).ToLower(CultureInfo.CurrentCulture)}");
        }
        catch (Exception e)
        {
            Notify("Test intervals", $"Could not save the interval: {e.Message}", success: false);
        }
    }
}
