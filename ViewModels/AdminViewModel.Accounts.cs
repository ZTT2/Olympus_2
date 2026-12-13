using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A word shown about an account in the accounts table's State column (ADM-04), in a status pill tone.</summary>
public sealed record AccountState(string Text, string Tone, string Tip)
{
    /// <summary>The state asks the administrator to act (the Needs attention chip).</summary>
    public bool NeedsAttention => Tone == StatusBadgeCell.Warn;
}

/// <summary>
/// Administration › Accounts (ADM-02, ADM-03, ADM-04): the accounts table under the standard filter bar, with Access and State as
/// pills, Edit, Reset Password and a ⋯ menu at the end of the hovered or selected row, and the account editor in a side sheet
/// beside the table.
/// </summary>
public partial class AdminViewModel
{
    public const string AccessKey = "Access", AttentionKey = "Attention";

    /// <summary>An account not signed in for this long shows "Not signed in for 90+ days".</summary>
    internal static readonly TimeSpan DormantAfter = TimeSpan.FromDays(90);

    /// <summary>ADM.10: an access end date this close (or closer) shows "Access ends …" under Needs attention.</summary>
    internal static readonly TimeSpan AccessEndingWarning = TimeSpan.FromDays(7);

    public BulkObservableCollection<User> Users { get; } = new();

    /// <summary>The accounts the filter bar keeps; the accounts grid shows these.</summary>
    public BulkObservableCollection<User> VisibleUsers { get; } = new();

    public FilterBarState Filters { get; } = new();

    public FlatTreeDataGridSource<User> UserSource { get; }

    private Dictionary<int, int> _clientSiteCounts = new();
    private Dictionary<int, string> _pinnedReleases = new();

    private void CreateAccountFilters()
    {
        Filters.AddToggle(AttentionKey, "Needs attention", FilterChip.Warn);
        Filters.AddChoice(AccessKey, "Access", AccessLevels.Names.Select(PluralAccess));
        Filters.Changed += (_, _) => _ = ApplyUserFilter();
    }

    /// <summary>"Administrators" for the Administrator access level (the Access chip's choices).</summary>
    internal static string PluralAccess(string name) => name + "s";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedUser), nameof(CanDeleteSelected), nameof(SelectedIsYou))]
    private User? _selectedUser;

    public bool HasSelectedUser => SelectedUser is not null;
    public bool SelectedIsYou => IsYou(SelectedUser);
    public bool CanDeleteSelected => HasSelectedUser && !SelectedIsYou;

    private static bool IsYou(User? user) => user?.UserId is { } id && id == GlobalConfig.currentUser?.UserId;

    /// <summary>The account count shown after the Accounts tab's name.</summary>
    [ObservableProperty] private int _accountCount;

    private void LoadAccounts()
    {
        _ = Loading.Run("the accounts",
            () =>
            {
                var users = UserManager.GetUsers();
                var releases = ReleaseManager.GetReleases().ToDictionary(r => r.Id, r => r.Name);
                var pins = new Dictionary<int, string>();
                foreach (var id in users.Select(u => u.UserId).OfType<int>())
                    if (ReleaseManager.GetPin(id) is { } pin && releases.TryGetValue(pin.ReleaseId, out var name))
                        pins[id] = name;
                return (Users: users, SiteCounts: ClientAccess.CountSitesByUser(), Pins: pins);
            },
            data =>
            {
                var selectedId = SelectedUser?.UserId;
                _clientSiteCounts = data.SiteCounts;
                _pinnedReleases = data.Pins;
                Users.ReplaceAll(data.Users);
                PermissionMatrix.SetAccounts(data.Users);
                AccountCount = Users.Count;
                var admins = Users.Count(u => u.IsAdministrator);
                UserSummary = $"{Users.Count.Plural("account")} · {admins.Plural("administrator")}";
                if (Filters.Chip(AttentionKey) is { } attention) attention.Count = Users.Count(u => StatesOf(u, DateTime.Now).Any(s => s.NeedsAttention));
                FilterUsersNow();
                Select(Users.FirstOrDefault(u => u.UserId == selectedId));
                // ADM.15: the weekly digest counts the dormant accounts, so it is read once the accounts are.
                if (!_digestRead)
                {
                    _digestRead = true;
                    DigestLoad = LoadDigestAsync();
                }
            });
    }

    /// <summary>"All sites" for physicists and administrators; the number of assigned sites for clients.</summary>
    private string SitesText(User u)
    {
        if (u.CanUsePhysicistApplications) return "All sites";
        var n = SiteCount(u);
        return n switch { 0 => "None assigned", 1 => "1 site", _ => $"{n} sites" };
    }

    private int SiteCount(User u) => u.UserId is { } id && _clientSiteCounts.TryGetValue(id, out var c) ? c : 0;

    /// <summary>The words of an account's State column, most urgent first.</summary>
    internal IReadOnlyList<AccountState> StatesOf(User u, DateTime now)
    {
        var states = new List<AccountState>();
        // ADM.03, ADM.10: an account that can't sign in says so first; one whose access ends within a week needs attention.
        if (u.IsSuspended)
            states.Add(new AccountState("Suspended", StatusBadgeCell.Neutral,
                $"Suspended {u.SuspendedDate!.Value.ToLocalTime().ToString("d", System.Globalization.CultureInfo.CurrentCulture)}: this account can't sign in. Its name stays on audit entries and tests. Reactivate it from the ⋯ menu."));
        if (u.ActiveUntil is { } until)
        {
            var day = until.ToString("d MMM yyyy", System.Globalization.CultureInfo.CurrentCulture);
            if (u.AccessEnded(now))
                states.Add(new AccountState($"Access ended {day}", StatusBadgeCell.Neutral, "The access end date has passed: this account can't sign in. Edit › Active until changes it."));
            else if (until.Date - now.Date <= AccessEndingWarning)
                states.Add(new AccountState($"Access ends {day}", StatusBadgeCell.Warn, "This account can't sign in after this day (Edit › Active until)."));
        }

        if (u.PasswordResetRequired)
            states.Add(new AccountState("Must change password", StatusBadgeCell.Warn,
                "This account uses a default or temporary password and must choose a new one at the next sign-in."));
        if (u.AccessLevel == AccessLevels.Client && SiteCount(u) == 0)
            states.Add(new AccountState("No sites assigned", StatusBadgeCell.Warn, "This client sees nothing until sites are assigned (Edit › Sites)."));
        if (u.LastLogin is { } last && now - last.ToLocalTime() > DormantAfter && u.CanSignIn(now))
            states.Add(new AccountState("Not signed in for 90+ days", StatusBadgeCell.Warn, $"Last signed in {u.LastLoginDisplay}."));
        if (u.UserId is { } id && _pinnedReleases.TryGetValue(id, out var release))
            states.Add(new AccountState($"{release} pinned", StatusBadgeCell.Info, $"Tests with the suites of release {release}, not the practice default."));
        return states;
    }

    // The filter bar keeps the accounts whose name, title, role or access matches the search and the chips (off the UI thread).
    private async System.Threading.Tasks.Task ApplyUserFilter()
    {
        var now = DateTime.Now;
        var attention = Users.ToDictionary(u => u, u => StatesOf(u, now).Any(s => s.NeedsAttention));
        if (await Filters.FilterAsync(Users, (u, q) => Keep(u, q, attention[u])) is not { } kept) return;
        ShowUsers(kept);
    }

    // The same filter at once, after a load (the selection is put back straight after).
    private void FilterUsersNow()
    {
        var now = DateTime.Now;
        var query = Filters.Query;
        ShowUsers(Users.Where(u => Keep(u, query, StatesOf(u, now).Any(s => s.NeedsAttention))).ToList());
    }

    private static bool Keep(User u, FilterQuery q, bool needsAttention) =>
        q.Matches(u.Username, u.DisplayName, TitleAndRole(u), u.AccessLevelName)
        && (q.ValueOf(AccessKey) is not { } access || PluralAccess(u.AccessLevelName) == access)
        && (!q.IsOn(AttentionKey) || needsAttention);

    private void ShowUsers(IReadOnlyList<User> users)
    {
        var selected = SelectedUser;
        VisibleUsers.ReplaceAll(users);
        Select(selected);
    }

    private void Select(User? user)
    {
        if (user is null) return;
        _ = Attempt(() =>
        {
            for (var i = 0; i < UserSource.Rows.Count; i++)
            {
                if (!ReferenceEquals(UserSource.Rows[i].Model, user)) continue;
                UserSource.RowSelection!.SelectedIndex = new IndexPath(i);
                return;
            }
        }, "Could not select the account.");
    }

    // ------------------------------------------------------------- cells

    /// <summary>The access level as a pill: Administrator info, Physicist ok, Client and Trainee neutral.</summary>
    internal static string AccessTone(int? level) => level switch
    {
        AccessLevels.Administrator => StatusBadgeCell.Info,
        AccessLevels.Physicist => StatusBadgeCell.Ok,
        _ => StatusBadgeCell.Neutral
    };

    private static Control AccessCell(User? user) => user is null
        ? new TextBlock()
        : new StatusPill { Tone = AccessTone(user.AccessLevel), Text = user.AccessLevelName, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };

    private Control StateCell(User? user)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Classes = { "AccountStates" }, VerticalAlignment = VerticalAlignment.Center };
        if (user is null) return panel;
        foreach (var state in StatesOf(user, DateTime.Now))
        {
            var pill = new StatusPill { Tone = state.Tone, Text = state.Text };
            ToolTip.SetTip(pill, state.Tip);
            panel.Children.Add(pill);
        }

        return panel;
    }

    /// <summary>Edit (F2), Reset Password and ⋯ (Delete), shown at the end of the hovered or selected row (ADM-03).</summary>
    private Control RowActionsCell(User? user)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Classes = { "AccountRowActions" }, VerticalAlignment = VerticalAlignment.Center };
        if (user is null) return panel;
        panel.Children.Add(IconButton(LucideIconKind.Pencil, "Edit the account (F2, or Enter)", EditUserCommand, user));
        panel.Children.Add(IconButton(LucideIconKind.KeyRound, "Reset the account's password", ResetPasswordCommand, user));
        var delete = new MenuItem
        {
            Header = "Delete", Classes = { "Destructive" }, InputGesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.Delete),
            Command = DeleteUserCommand, CommandParameter = user, IsEnabled = !IsYou(user),
            Icon = new LucideIcon { Kind = LucideIconKind.Trash }
        };
        // ADM.03: suspend (blocks sign-in, keeps the person) or reactivate; ADM.09: this account's sign-ins on the Security tab.
        var suspend = new MenuItem
        {
            Header = user.IsSuspended ? "Reactivate" : "Suspend", Command = ToggleSuspendCommand, CommandParameter = user,
            IsEnabled = user.IsSuspended || !IsYou(user),
            Icon = new LucideIcon { Kind = user.IsSuspended ? LucideIconKind.UserCheck : LucideIconKind.UserMinus }
        };
        var history = new MenuItem
        {
            Header = "Sign-in History", Command = ShowSignInHistoryCommand, CommandParameter = user,
            Icon = new LucideIcon { Kind = LucideIconKind.LogIn }
        };
        var more = IconButton(LucideIconKind.Ellipsis, IsYou(user) ? "More actions (you can't suspend or delete the account you're signed in with)" : "More actions", null, user);
        more.Flyout = new MenuFlyout { Items = { history, suspend, new Separator(), delete } };
        panel.Children.Add(more);
        return panel;
    }

    private static Button IconButton(LucideIconKind icon, string tip, System.Windows.Input.ICommand? command, User user)
    {
        var button = new Button
        {
            Classes = { "Ghost", "IconButton" }, Content = new LucideIcon { Kind = icon }, Command = command, CommandParameter = user
        };
        ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, tip);
        return button;
    }

    // ------------------------------------------------------------- user commands

    /// <summary>The account editor, in the side sheet beside the table (ADM-02).</summary>
    public SideSheetState<UserEditorViewModel> Sheet { get; } = new();

    [RelayCommand]
    private void AddUser() => OpenEditor(null);

    /// <summary>Edit the given account (a row's pencil) or the selected one (F2, Enter).</summary>
    [RelayCommand]
    private void EditUser(User? user)
    {
        if ((user ?? SelectedUser) is { } u) OpenEditor(u);
    }

    private void OpenEditor(User? existing)
    {
        if (Sheet.Editor is { } open)
        {
            if (existing is not null && open.Existing?.UserId == existing.UserId) return;   // already open
            if (open.IsDirty)
            {
                NotifyUser("Administration", "Save or cancel the account you are editing first.", success: false);
                return;
            }
        }

        if (existing is not null) Select(existing);
        var editor = new UserEditorViewModel(Dialog, existing) { Sheet = Sheet };
        Sheet.Open(editor, (closed, saved) =>
        {
            if (!saved) return;
            Refresh();
            if (closed.Result is { } result) Select(Users.FirstOrDefault(u => u.UserId == result.UserId));
            NotifyUser("Administration", existing is null ? "Account created" : "Account saved");
            // Editing your own account changes the name shown in the sidebar.
            if (closed.Result?.UserId is { } id && id == GlobalConfig.currentUser?.UserId)
                UserAuthentication.NotifyCurrentUserUpdated();
        });
    }

    [RelayCommand]
    private void ResetPassword(User? user)
    {
        if ((user ?? SelectedUser) is not { } target) return;
        var vm = new SetPasswordViewModel(Dialog, target);
        Dialog.CreateDialog(vm)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                NotifyUser("Administration", $"Password changed for {target.Username}");
                LoadAccounts();
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteUser(User? user)
    {
        if ((user ?? SelectedUser) is not { } target || IsYou(target)) return;
        Dialog.CreateDialog($"Delete the account \"{target.Username}\"?",
                $"{target.DisplayName} will no longer be able to sign in. Their shielding designs and other records are kept.")
            .WithPrimaryButton("Delete", () =>
                {
                    if (Try("Administration", () => UserManager.DeleteUser(target.UserId, GlobalConfig.currentUser?.UserId),
                            "Account deleted", "Could not delete the account."))
                    {
                        if (Sheet.Editor?.Existing?.UserId == target.UserId) Sheet.Close(saved: false);
                        Refresh();
                    }

                    Dialog.Close(true);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>
    /// ADM.03: Suspend asks first (the person can't sign in until reactivated; their name stays on audit entries and tests);
    /// Reactivate does it at once.
    /// </summary>
    [RelayCommand]
    private void ToggleSuspend(User? user)
    {
        if ((user ?? SelectedUser) is not { UserId: { } id } target) return;
        if (target.IsSuspended)
        {
            if (Try("Administration", () => UserManager.SetSuspended(id, suspended: false), $"{target.Username} can sign in again", "Could not reactivate the account."))
                LoadAccounts();
            return;
        }

        if (IsYou(target))
        {
            NotifyUser("Administration", UserManager.SuspendOwnRefusal, success: false);
            return;
        }

        Dialog.CreateDialog($"Suspend the account \"{target.Username}\"?",
                $"{target.DisplayName} can't sign in until you reactivate the account. Nothing is deleted: their name stays on audit entries, tests and reports.")
            .WithPrimaryButton("Suspend", () =>
                {
                    Dialog.Close(true);
                    if (Try("Administration", () => UserManager.SetSuspended(id, suspended: true), $"{target.Username} is suspended", "Could not suspend the account."))
                        LoadAccounts();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>Delete in the side sheet's ⋯ menu: the account being edited.</summary>
    [RelayCommand]
    private void DeleteEdited()
    {
        if (Sheet.Editor?.Existing is { } user) DeleteUser(user);
    }
}
