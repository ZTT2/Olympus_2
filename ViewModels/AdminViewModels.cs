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

/// <summary>A count shown in the Admin page's system panel.</summary>
public sealed record SystemCount(string Label, string Value);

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

    // ------------------------------------------------------------- automatic backups and restore

    public ObservableCollection<BackupInfo> Backups { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelectedBackup))]
    private BackupInfo? _selectedBackup;

    public bool HasSelectedBackup => SelectedBackup is not null;
    public bool HasBackups => Backups.Count > 0;
    public string BackupFolder => BackupService.Folder;
    public string LogFolder => LogService.Folder;

    [ObservableProperty] private string _backupSummary = string.Empty;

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
            var result = await Task.Run(() => DemoDataService.Add());
            Notify("Demonstration data", result.Message, success: result.Units > 0);
            LoadSystemInfo();
        }
        catch (Exception e)
        {
            Notify("Demonstration data", $"Could not add the demonstration data: {e.Message}", success: false);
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
            var result = await Task.Run(() => DemoDataService.Remove());
            Notify("Demonstration data", result.Message);
            LoadSystemInfo();
        }
        catch (Exception e)
        {
            Notify("Demonstration data", $"Could not remove the demonstration data: {e.Message}", success: false);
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

    private void Notify(string title, string message, bool success = true)
    {
        var toast = Toast.CreateToast(title).WithContent(message).DismissOnClick();
        if (success) toast.ShowSuccess();
        else toast.Show();
    }
}

/// <summary>A site in the account editor's checklist (which sites a client account can view).</summary>
public partial class SiteChoice : ObservableObject
{
    public SiteChoice(Sites site, bool selected)
    {
        SiteId = site.SiteID ?? 0;
        Name = site.Name ?? "Unnamed site";
        Detail = string.Join(" · ", new[] { site.FacilityName, site.City, site.State }.Where(x => !string.IsNullOrWhiteSpace(x)));
        _isSelected = selected;
    }

    public int SiteId { get; }
    public string Name { get; }
    public string Detail { get; }

    [ObservableProperty] private bool _isSelected;
}

/// <summary>Create or edit a user account.</summary>
public partial class UserEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly User? _existing;

    public UserEditorViewModel(DialogManager dialog, User? existing)
    {
        _dialog = dialog;
        _existing = existing;
        _username = existing?.Username;
        _firstName = existing?.FirstName;
        _lastName = existing?.LastName;
        _userTitle = existing?.Title;
        _role = existing?.Role;
        _email = existing?.EMail;
        _phone = existing?.PhoneNumber;
        _office = existing?.OfficeNumber;
        _accessLevelName = AccessLevels.Name(existing?.AccessLevel ?? AccessLevels.Default);
        LoadSiteChoices(existing?.UserId);
    }

    // ------------------------------------------------------------- client sites

    /// <summary>Every site, ticked when the account may view it (used for client accounts).</summary>
    public ObservableCollection<SiteChoice> SiteChoices { get; } = new();

    public bool IsClient => AccessLevels.FromName(AccessLevelName) == AccessLevels.Client;
    public bool HasSiteChoices => SiteChoices.Count > 0;

    public string SitesHint => SiteChoices.Count == 0
        ? "There are no sites yet. Add sites on the Equipment Manager page, then assign them here."
        : "The client sees only these sites, and their units, shielding designs and reports, in the Client Report Viewer. They can't change anything.";

    partial void OnAccessLevelNameChanged(string value) => OnPropertyChanged(nameof(IsClient));

    private void LoadSiteChoices(int? userId)
    {
        try
        {
            var assigned = new ClientAccess().GetSiteIds(userId);
            foreach (var site in new EquipmentManager().GetSites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
                if (site.SiteID is { } id)
                    SiteChoices.Add(new SiteChoice(site, assigned.Contains(id)));
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load sites for the account editor: {e.Message}");
        }
    }

    [RelayCommand]
    private void SelectAllSites()
    {
        foreach (var choice in SiteChoices) choice.IsSelected = true;
    }

    [RelayCommand]
    private void SelectNoSites()
    {
        foreach (var choice in SiteChoices) choice.IsSelected = false;
    }

    public bool IsNew => _existing is null;
    public string DialogTitle => IsNew ? "New Account" : $"Edit {_existing!.Username}";

    public string Subtitle => IsNew
        ? "Create a sign-in for someone. They'll be asked to choose their own password the first time they sign in."
        : "Change the account's details or access level. Use Reset Password on the Admin page to change its password.";

    public IReadOnlyList<string> AccessLevelOptions => AccessLevels.Names;

    [ObservableProperty] private string? _username;
    [ObservableProperty] private string? _firstName;
    [ObservableProperty] private string? _lastName;
    [ObservableProperty] private string? _userTitle;
    [ObservableProperty] private string? _role;
    [ObservableProperty] private string? _email;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _office;
    [ObservableProperty] private string _accessLevelName;
    [ObservableProperty] private string? _password;
    [ObservableProperty] private string? _confirmPassword;
    [ObservableProperty] private bool _requirePasswordChange = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    public User? Result { get; private set; }

    [RelayCommand]
    private void Save()
    {
        if (IsNew)
        {
            if (UserManager.PasswordProblem(Password) is { } problem)
            {
                ValidationMessage = problem;
                return;
            }

            if (Password != ConfirmPassword)
            {
                ValidationMessage = "The passwords don't match.";
                return;
            }
        }

        var user = _existing?.Clone() ?? new User();
        user.Username = Username?.Trim();
        user.FirstName = Blank(FirstName);
        user.LastName = Blank(LastName);
        user.Title = Blank(UserTitle);
        user.Role = Blank(Role);
        user.EMail = Blank(Email);
        user.PhoneNumber = Blank(Phone);
        user.OfficeNumber = Blank(Office);
        user.AccessLevel = AccessLevels.FromName(AccessLevelName);

        try
        {
            var manager = new UserManager();
            if (IsNew)
            {
                user.PasswordResetRequired = RequirePasswordChange;
                manager.AddUser(user, Password!);
            }
            else
            {
                manager.UpdateUser(user);
            }

            // Only client accounts are limited to sites; other accounts see everything, so clear any old list.
            new ClientAccess().SetSites(user.UserId,
                IsClient ? SiteChoices.Where(c => c.IsSelected).Select(c => c.SiteId) : Array.Empty<int>());
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            ValidationMessage = e.Message;
            return;
        }
        catch (Exception e)
        {
            ValidationMessage = $"Could not save the account: {e.Message}";
            return;
        }

        Result = user;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>An administrator sets a new password for an account.</summary>
public partial class SetPasswordViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly User _user;

    public SetPasswordViewModel(DialogManager dialog, User user)
    {
        _dialog = dialog;
        _user = user;
    }

    public string DialogTitle => $"Reset Password for {_user.Username}";
    public string Subtitle => "Set a temporary password and give it to the person. Ask them to change it when they sign in.";

    [ObservableProperty] private string? _password;
    [ObservableProperty] private string? _confirmPassword;
    [ObservableProperty] private bool _requirePasswordChange = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);
    public bool Saved { get; private set; }

    [RelayCommand]
    private void Save()
    {
        if (UserManager.PasswordProblem(Password) is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        if (Password != ConfirmPassword)
        {
            ValidationMessage = "The passwords don't match.";
            return;
        }

        try
        {
            new UserManager().SetPassword(_user.UserId, Password!, RequirePasswordChange);
        }
        catch (Exception e)
        {
            ValidationMessage = e.Message;
            return;
        }

        Saved = true;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}

/// <summary>A modality and its standard test interval on the Admin page (saved as soon as it changes).</summary>
public partial class ModalityIntervalRow : ObservableObject
{
    private readonly Action<ModalityIntervalRow, int> _changed;
    private readonly bool _loading;

    public ModalityIntervalRow(string modality, int months, Action<ModalityIntervalRow, int> changed)
    {
        _changed = changed;
        Modality = modality;
        Options = TestSchedule.ModalityChoices(months);
        _loading = true;
        Choice = Options.FirstOrDefault(o => o.Months == months);
        _loading = false;
    }

    public string Modality { get; }
    public IReadOnlyList<IntervalChoice> Options { get; }

    [ObservableProperty] private IntervalChoice? _choice;

    partial void OnChoiceChanged(IntervalChoice? value)
    {
        if (_loading || value?.Months is not { } months) return;
        _changed(this, months);
    }
}
