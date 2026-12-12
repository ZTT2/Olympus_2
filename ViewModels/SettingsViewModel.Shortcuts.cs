using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>One shortcut on Settings › Keyboard shortcuts (SET.14): its action, the key in force, a new key being chosen and why it can't be used.</summary>
public sealed partial class ShortcutBindingRow : ObservableObject
{
    private readonly SettingsViewModel _owner;

    public ShortcutBindingRow(KeyboardShortcut shortcut, SettingsViewModel owner)
    {
        Shortcut = shortcut;
        _owner = owner;
        _draft = shortcut.KeyText;
    }

    public KeyboardShortcut Shortcut { get; }
    public string Action => Shortcut.Action;
    public string DefaultKey => Shortcut.Keys[0];
    public string CurrentKey => Shortcut.KeyText;
    public bool IsChanged => CurrentKey != DefaultKey;

    /// <summary>The key typed or pressed in the box; Use Key puts it in force.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Problem), nameof(HasProblem), nameof(CanUse))]
    private string? _draft;

    /// <summary>Why the draft key can't be used (a conflict names the other shortcut); null when it can, or nothing changed.</summary>
    public string? Problem => Draft == CurrentKey ? null : ShortcutBindings.Problem(Shortcut, Draft);

    public bool HasProblem => Problem is not null;
    public bool CanUse => Draft != CurrentKey && Problem is null;

    [RelayCommand]
    private void Use() => _owner.BindShortcut(this, Draft);

    [RelayCommand]
    private void ResetToDefault() => _owner.BindShortcut(this, null);

    /// <summary>The key in force changed: the row shows it.</summary>
    internal void Refresh()
    {
        Draft = CurrentKey;
        OnPropertyChanged(nameof(CurrentKey));
        OnPropertyChanged(nameof(IsChanged));
        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(HasProblem));
        OnPropertyChanged(nameof(CanUse));
    }
}

/// <summary>
/// Settings › Keyboard shortcuts (SET.14): the shell's shortcuts with the key in force, a box that takes the new key as it is
/// pressed, the conflict with another shortcut named, Use Key and Reset to Default; kept per account on this computer
/// (<c>shortcuts.json</c>), with Undo and a line in the change history.
/// </summary>
public partial class SettingsViewModel
{
    public const string ShortcutsSection = "shortcuts";

    /// <summary>The account's keys on this computer; the data folder's (tests give their own).</summary>
    internal ShortcutBindingStore ShortcutStore { get; set; } = ShortcutBindingStore.Default;

    public ObservableCollection<ShortcutBindingRow> ShortcutRows { get; } = [];

    private void LoadShortcuts()
    {
        if (GlobalConfig.currentUser?.UserId is { } id) ShortcutBindings.ApplyFor(id, ShortcutStore);
        ShortcutRows.Clear();
        foreach (var shortcut in ShortcutBindings.Rebindable) ShortcutRows.Add(new ShortcutBindingRow(shortcut, this));
    }

    /// <summary>Puts <paramref name="key"/> (null: the default) in force for the row's shortcut, saves it and offers Undo.</summary>
    internal void BindShortcut(ShortcutBindingRow row, string? key)
    {
        if (GlobalConfig.currentUser?.UserId is not { } id) return;
        if (key is not null && ShortcutBindings.Problem(row.Shortcut, key) is not null) return;
        var before = row.CurrentKey;
        if (!SaveShortcutKey(id, row.Shortcut, key)) return;
        RecordChange(ShortcutsSection, row.Action, before, row.CurrentKey);
        var undoKey = before == row.DefaultKey ? null : before;
        OfferUndo($"{row.Action}: {row.CurrentKey}", () => SaveShortcutKey(id, row.Shortcut, undoKey));
    }

    private bool SaveShortcutKey(int userId, KeyboardShortcut shortcut, string? key)
    {
        var keys = new Dictionary<string, string>(ShortcutBindings.Current, System.StringComparer.Ordinal);
        if (key is null || ShortcutBindings.Text(KeyboardShortcuts.Parse(key)!) == shortcut.Keys[0]) keys.Remove(shortcut.Id);
        else keys[shortcut.Id] = key;
        if (!ShortcutStore.Save(userId, new ShortcutBindingSet { Keys = keys }))
        {
            Notify("The shortcut could not be saved.", success: false);
            return false;
        }
        ShortcutBindings.Apply(keys);
        foreach (var row in ShortcutRows) row.Refresh();
        return true;
    }

    /// <summary>Reset Section: every shortcut back to its own key.</summary>
    private System.Action? ResetShortcuts()
    {
        if (GlobalConfig.currentUser?.UserId is not { } id || ShortcutBindings.Current.Count == 0) return null;
        var before = new Dictionary<string, string>(ShortcutBindings.Current, System.StringComparer.Ordinal);
        if (!ShortcutStore.Save(id, new ShortcutBindingSet())) return null;
        ShortcutBindings.Apply(null);
        foreach (var row in ShortcutRows) row.Refresh();
        return () =>
        {
            if (!ShortcutStore.Save(id, new ShortcutBindingSet { Keys = before })) return;
            ShortcutBindings.Apply(before);
            foreach (var row in ShortcutRows) row.Refresh();
        };
    }
}
