using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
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
        Toast = new ToastManager();

        UserSource = new FlatTreeDataGridSource<User>(Users)
            .WithTextColumn("Username", u => u.Username, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Name", u => u.DisplayName, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Title / role", u => TitleAndRole(u), o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Access", u => u.AccessLevelName, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Sites", u => SitesText(u), o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Last sign-in", u => u.LastLoginDisplay, o => { o.CanUserResize = false; o.IsReadOnly = true; o.CanUserSortColumn = true; });
        UserSource.RowSelection!.SelectionChanged += (_, _) => SelectedUser = UserSource.RowSelection?.SelectedItem;

        IsAuthorised = HomeViewModel.CanOpenAdmin;
        if (IsAuthorised) Refresh();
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
        Select(Users.FirstOrDefault(u => u.UserId == selectedId));
        LoadSystemInfo();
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
                $"Units whose serial number starts with {DemoDataService.SerialPrefix}, their tests, and the reference models " +
                "added with them will be permanently removed. Nothing else is changed.")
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
    public static void BackupTo(string path)
    {
        if (File.Exists(path)) File.Delete(path);
        using var source = new SqliteConnection(GlobalConfig.ConnectionString);
        using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        source.Open();
        target.Open();
        source.BackupDatabase(target);
    }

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
