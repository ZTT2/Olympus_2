using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// A saved pane layout of the DICOM Viewer (DCM.16): the number of panes, the links, the compare mode, and the window and
/// colour table of the panes, for one modality ("ACR 4-up", "Year on year"). Window values are null when the layout keeps
/// each series' own window.
/// </summary>
public sealed record ViewerLayout(
    string Name, string Modality, int Panes, bool SyncSlices, bool SyncWindow, bool SyncZoom,
    ImageCompareMode Compare, double? WindowCentre, double? WindowWidth, string? Lut)
{
    /// <summary>"ACR 4-up · 2 × 2" for the layout menu.</summary>
    public string MenuText => $"{Name} · {(Panes switch { 1 => "1 × 1", 2 => "1 × 2", _ => "2 × 2" })}";
}

/// <summary>
/// The saved viewer layouts of this computer, per account (<c>viewer-layouts.json</c> in the app folder; local, not synced, like
/// the DICOM listener's settings). Pure file reading and writing; a damaged file reads as no layouts and is logged by the caller.
/// </summary>
public static class ViewerLayouts
{
    public const string FileName = "viewer-layouts.json";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private sealed record Stored(Dictionary<string, List<ViewerLayout>> ByAccount);

    /// <summary>Every layout of <paramref name="account"/> in <paramref name="folder"/>, by modality then name.</summary>
    public static IReadOnlyList<ViewerLayout> Load(string folder, string account)
    {
        var all = Read(folder);
        return all.ByAccount.TryGetValue(account, out var list)
            ? list.OrderBy(l => l.Modality, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
            : [];
    }

    /// <summary>The layouts offered for a modality: that modality's first, then the ones for any modality (empty modality).</summary>
    public static IReadOnlyList<ViewerLayout> For(IReadOnlyList<ViewerLayout> layouts, string? modality) =>
        layouts.Where(l => l.Modality.Length == 0 || string.Equals(l.Modality, modality, StringComparison.OrdinalIgnoreCase))
            .OrderBy(l => l.Modality.Length == 0 ? 1 : 0).ToList();

    /// <summary>Saves (or replaces, by name and modality) one layout of <paramref name="account"/>.</summary>
    public static void Save(string folder, string account, ViewerLayout layout)
    {
        var all = Read(folder);
        if (!all.ByAccount.TryGetValue(account, out var list)) all.ByAccount[account] = list = new List<ViewerLayout>();
        list.RemoveAll(l => Same(l, layout));
        list.Add(layout);
        Write(folder, all);
    }

    /// <summary>Deletes one layout of <paramref name="account"/>; nothing happens when it is not there.</summary>
    public static void Delete(string folder, string account, ViewerLayout layout)
    {
        var all = Read(folder);
        if (all.ByAccount.TryGetValue(account, out var list) && list.RemoveAll(l => Same(l, layout)) > 0) Write(folder, all);
    }

    private static bool Same(ViewerLayout a, ViewerLayout b) =>
        string.Equals(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase) && string.Equals(a.Modality, b.Modality, StringComparison.OrdinalIgnoreCase);

    private static Stored Read(string folder)
    {
        var path = Path.Combine(folder, FileName);
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Stored>(File.ReadAllText(path), Options) is { ByAccount: not null } s) return s;
        }
        catch (JsonException)
        {
            // A damaged file reads as no layouts; the next save writes a good one.
        }
        return new Stored(new Dictionary<string, List<ViewerLayout>>());
    }

    private static void Write(string folder, Stored all)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(all, Options));
        File.Move(temp, path, overwrite: true);
    }
}
