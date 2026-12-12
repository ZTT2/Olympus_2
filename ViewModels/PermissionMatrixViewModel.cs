using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One row of the preset matrix: a permission and whether each access level has it by default.</summary>
public sealed class PermissionPresetRow(PermissionInfo info)
{
    public string Label => info.Label;
    public string Description => info.Description;
    public bool Administrator => info.InPreset(AccessLevels.Administrator);
    public bool Physicist => info.InPreset(AccessLevels.Physicist);
    public bool Trainee => info.InPreset(AccessLevels.Trainee);
    public bool Client => info.InPreset(AccessLevels.Client);

    /// <summary>"Per physicist account", or why it stays fixed by access level.</summary>
    public string Change => info.Editable ? "Per physicist account" : $"Fixed: {info.FixedReason}";

    public bool Editable => info.Editable;
}

/// <summary>One permission of the chosen physicist account: its preset value and, for an editable one, the value it gets.</summary>
public sealed partial class PermissionAccountRow : ObservableObject
{
    private readonly Action _changed;

    public PermissionAccountRow(PermissionInfo info, bool allowed, Action changed)
    {
        Info = info;
        _allowed = allowed;
        _changed = changed;
    }

    public PermissionInfo Info { get; }
    public string Label => Info.Label;
    public string Description => Info.Description;
    public bool Editable => Info.Editable;
    public bool Preset => Info.InPreset(Permissions.OverridableLevel);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsChanged))] private bool _allowed;

    /// <summary>The account differs from the physicist preset here.</summary>
    public bool IsChanged => Allowed != Preset;

    partial void OnAllowedChanged(bool value) => _changed();
}

/// <summary>
/// Administration › Permissions (ADM.16): the permission catalogue against the four access levels (the presets, read-only),
/// and one physicist account's permissions, where an administrator turns the editable ones on or off. Saving goes through
/// <see cref="UserManager.SetPermissionOverrides"/> (administrators only, audited).
/// </summary>
public sealed partial class PermissionMatrixViewModel : ObservableObject
{
    private readonly Action<string, string, bool> _notify;

    public PermissionMatrixViewModel(Action<string, string, bool> notify)
    {
        _notify = notify;
        PresetRows = Permissions.All.Select(p => new PermissionPresetRow(p)).ToList();
    }

    public IReadOnlyList<PermissionPresetRow> PresetRows { get; }

    /// <summary>The physicist accounts (only they take overrides).</summary>
    public ObservableCollection<User> Accounts { get; } = new();

    public ObservableCollection<PermissionAccountRow> AccountRows { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasAccount))] [NotifyCanExecuteChangedFor(nameof(UsePresetCommand))]
    private User? _selectedAccount;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SaveCommand))] private bool _hasChanges;

    public bool HasAccount => SelectedAccount is not null;
    public bool HasNoAccounts => Accounts.Count == 0;

    /// <summary>Takes the Accounts tab's list; keeps the chosen account when it is still a physicist.</summary>
    public void SetAccounts(IEnumerable<User> users)
    {
        var keep = SelectedAccount?.UserId;
        Accounts.Clear();
        foreach (var user in users.Where(u => u.AccessLevel == Permissions.OverridableLevel)) Accounts.Add(user);
        OnPropertyChanged(nameof(HasNoAccounts));
        SelectedAccount = Accounts.FirstOrDefault(u => u.UserId == keep) ?? Accounts.FirstOrDefault();
        ShowAccount();
    }

    partial void OnSelectedAccountChanged(User? value) => ShowAccount();

    private void ShowAccount()
    {
        AccountRows.Clear();
        if (SelectedAccount is { } user)
            foreach (var info in Permissions.All)
                AccountRows.Add(new PermissionAccountRow(info, Permissions.Has(user, info.Permission), OnRowChanged));
        HasChanges = false;
    }

    private void OnRowChanged() =>
        HasChanges = SelectedAccount is { } user && AccountRows.Any(r => r.Editable && r.Allowed != Permissions.Has(user, r.Info.Permission));

    /// <summary>Sets every editable permission back to the physicist preset (saved with Save).</summary>
    [RelayCommand(CanExecute = nameof(HasAccount))]
    private void UsePreset()
    {
        foreach (var row in AccountRows.Where(r => r.Editable)) row.Allowed = row.Preset;
    }

    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Save()
    {
        if (SelectedAccount is not { UserId: { } id } user) return;
        try
        {
            var overrides = AccountRows.Where(r => r.Editable).ToDictionary(r => r.Info.Permission, r => r.Allowed);
            UserManager.SetPermissionOverrides(id, overrides);
            user.PermissionOverrides = UserManager.GetUser(id)?.PermissionOverrides;
            ShowAccount();
            _notify("Permissions", $"Saved the permissions of {user.DisplayName}.", true);
        }
        catch (UnauthorizedAccessException e)
        {
            _notify("Permissions", e.Message, false);
        }
        catch (InvalidOperationException e)
        {
            _notify("Permissions", e.Message, false);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Error("Could not save the permissions", e);
            _notify("Permissions", "Could not save the permissions. Try again.", false);
        }
    }
}
