using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;

namespace Olympus_2.Services;

/// <summary>
/// Classes on every window of the app, kept by named group (SET.07: "a11y"; field mode). A style under a window class
/// (<c>Window.a11yReduceMotion :is(Control)</c>) then reaches every control. Windows opened later get the classes when they load.
/// Call on the UI thread.
/// </summary>
public static class WindowClasses
{
    private static readonly Dictionary<string, IReadOnlyList<string>> Groups = new(StringComparer.Ordinal);
    private static readonly List<WeakReference<TopLevel>> Windows = new();
    private static bool _tracking;

    /// <summary>The classes of every group, as every window carries them.</summary>
    public static IReadOnlyList<string> All
    {
        get
        {
            lock (Groups) return Groups.Values.SelectMany(g => g).Distinct(StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>Puts a group's classes on every window, in place of the group's earlier ones.</summary>
    public static void Set(string group, IReadOnlyList<string> classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        IReadOnlyList<string> before;
        lock (Groups)
        {
            before = Groups.TryGetValue(group, out var old) ? old : [];
            Groups[group] = classes.ToList();
        }
        Track();
        foreach (var top in LiveWindows()) Apply(top, before);
    }

    private static void Track()
    {
        if (_tracking) return;
        _tracking = true;
        Control.LoadedEvent.AddClassHandler<TopLevel>((top, _) => Remember(top));
    }

    private static void Remember(TopLevel top)
    {
        lock (Windows)
        {
            Windows.RemoveAll(w => !w.TryGetTarget(out var t) || ReferenceEquals(t, top));
            Windows.Add(new WeakReference<TopLevel>(top));
        }
        Apply(top, []);
    }

    private static List<TopLevel> LiveWindows()
    {
        var found = new List<TopLevel>();
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            found.AddRange(desktop.Windows);
        lock (Windows)
        {
            Windows.RemoveAll(w => !w.TryGetTarget(out _));
            found.AddRange(Windows.Select(w => w.TryGetTarget(out var t) ? t : null).OfType<TopLevel>());
        }
        return found.Distinct().ToList();
    }

    private static void Apply(TopLevel top, IReadOnlyList<string> removed)
    {
        var wanted = All;
        foreach (var c in removed)
            if (!wanted.Contains(c)) top.Classes.Remove(c);
        foreach (var c in wanted)
            if (!top.Classes.Contains(c)) top.Classes.Add(c);
    }
}
