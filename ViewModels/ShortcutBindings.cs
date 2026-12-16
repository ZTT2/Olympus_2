using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>An account's own keys for the shell's shortcuts (SET.14): shortcut ID (<see cref="KeyboardShortcut.Id"/>) → key text.</summary>
public sealed class ShortcutBindingSet
{
    public Dictionary<string, string> Keys { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>Each account's <see cref="ShortcutBindingSet"/> on this computer: <c>shortcuts.json</c> in the data folder (local, never synced).</summary>
public sealed class ShortcutBindingStore(Func<string> path) : AccountStateStore<ShortcutBindingSet>(path, FileName)
{
    public const string FileName = "shortcuts.json";

    public static ShortcutBindingStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}

/// <summary>
/// Settings › Keyboard shortcuts (SET.14): the keys the signed-in account chose for the shell's shortcuts, read by
/// <see cref="KeyboardShortcut.CurrentKeys"/>, so the shell, the shortcuts list and tooltips follow at once. Only
/// <see cref="KeyboardShortcut.CanRebind"/> shortcuts take another key, and never one another shortcut already uses.
/// </summary>
public static class ShortcutBindings
{
    private static Dictionary<string, string> _keys = new(StringComparer.Ordinal);

    /// <summary>Raised by every change, so cached gestures are read again.</summary>
    public static int Version { get; private set; }

    /// <summary>The account's own keys in force (shortcut ID → key text).</summary>
    public static IReadOnlyDictionary<string, string> Current => _keys;

    /// <summary>The shortcuts the user may rebind, in the list's order.</summary>
    public static IReadOnlyList<KeyboardShortcut> Rebindable => KeyboardShortcuts.Map.Where(s => s.CanRebind).ToList();

    /// <summary>The keys in force for <paramref name="shortcut"/>.</summary>
    public static IReadOnlyList<string> KeysFor(KeyboardShortcut shortcut) =>
        shortcut.CanRebind && _keys.TryGetValue(shortcut.Id, out var key) ? [key] : shortcut.Keys;

    /// <summary>Puts <paramref name="keys"/> in force; unknown shortcuts and keys that break a rule are left out.</summary>
    public static void Apply(IReadOnlyDictionary<string, string>? keys)
    {
        var kept = new Dictionary<string, string>(StringComparer.Ordinal);
        _keys = kept;
        Version++;
        if (keys is null) return;
        foreach (var (id, key) in keys)
        {
            if (Rebindable.FirstOrDefault(s => s.Id == id) is not { } shortcut || Problem(shortcut, key) is not null) continue;
            kept[id] = Text(KeyboardShortcuts.Parse(key)!);
            Version++;
        }
    }

    /// <summary>The account's saved keys (none signed in: the defaults). Called at sign-in.</summary>
    public static void ApplyFor(int? userId, ShortcutBindingStore? store = null) =>
        Apply(userId is { } id ? (store ?? ShortcutBindingStore.Default).Load(id).Keys : null);

    /// <summary>
    /// Why <paramref name="keyText"/> cannot be <paramref name="shortcut"/>'s key, or null when it can: a key the list can read, with
    /// Ctrl or Alt (or a function key), and not a key another shortcut already uses.
    /// </summary>
    public static string? Problem(KeyboardShortcut shortcut, string? keyText)
    {
        if (!shortcut.CanRebind) return "This shortcut's key cannot be changed.";
        if (string.IsNullOrWhiteSpace(keyText) || KeyboardShortcuts.Parse(keyText.Trim()) is not { } gesture)
            return "Press a key with Ctrl or Alt, or a function key.";
        var normal = KeyboardShortcuts.Normal(gesture);
        var isFunctionKey = normal.Key is >= Key.F1 and <= Key.F24;
        if (!isFunctionKey && (normal.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt)) == 0)
            return "Use Ctrl or Alt with the key (or a function key), so typing is never taken.";
        var other = KeyboardShortcuts.Map.FirstOrDefault(s => s.Id != shortcut.Id && !(shortcut.GivesWay && s.Scope == KeyScope.Field) && s.Gestures.Any(g => KeyboardShortcuts.Normal(g).Equals(normal)));
        return other is null ? null : $"Already used: {other.Action} ({other.Area}).";
    }

    /// <summary>The key text the list shows for a gesture: "Ctrl+Shift+K".</summary>
    public static string Text(KeyGesture gesture)
    {
        var normal = KeyboardShortcuts.Normal(gesture);
        var parts = new List<string>();
        if (normal.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (normal.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (normal.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        parts.Add(KeyName(normal.Key));
        return string.Join("+", parts);
    }

    private static string KeyName(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        Key.OemComma => ",",
        Key.OemQuestion => "/",
        _ => key.ToString()
    };
}
