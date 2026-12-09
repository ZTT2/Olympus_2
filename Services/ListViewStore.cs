using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// One list page's filter set, as text by filter name ("Folder" → "escalated", "ShowRetired" → "true"). A page reads only
/// the names it knows, so a name an older or newer version wrote is ignored, and a value it cannot read leaves that filter
/// as it is.
/// </summary>
public sealed class ListViewState : Dictionary<string, string>
{
    public ListViewState() : base(StringComparer.Ordinal) { }

    public ListViewState(IDictionary<string, string> values) : base(values, StringComparer.Ordinal) { }

    /// <summary>The text stored under <paramref name="key"/>, or null.</summary>
    public string? Text(string key) => TryGetValue(key, out var value) ? value : null;

    /// <summary>The true/false stored under <paramref name="key"/>, or null when it is missing or not a flag.</summary>
    public bool? Flag(string key) => TryGetValue(key, out var value) && bool.TryParse(value, out var flag) ? flag : null;

    /// <summary>The whole number stored under <paramref name="key"/>, or null when it is missing or not a number.</summary>
    public int? Number(string key) =>
        TryGetValue(key, out var value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>Sets (or, for null, removes) a text; returns this state, so a page can chain its filters.</summary>
    public ListViewState With(string key, string? value)
    {
        if (value is null) Remove(key);
        else this[key] = value;
        return this;
    }

    public ListViewState With(string key, bool value) => With(key, value ? "true" : "false");

    public ListViewState With(string key, int? value) => With(key, value?.ToString(CultureInfo.InvariantCulture));
}

/// <summary>A page whose filters are remembered per account (<see cref="ListViewMemory"/>) and can be saved as named views.</summary>
public interface IListViewPage
{
    /// <summary>The page's key in <c>list-views.json</c> (its page name; never shown).</summary>
    string ListViewKey { get; }

    /// <summary>The page's filters now.</summary>
    ListViewState CaptureListView();

    /// <summary>Puts the filters back; names it does not know and values it cannot use are ignored. Never throws.</summary>
    void ApplyListView(ListViewState state);
}

/// <summary>One page's entry for one account: the last filters used and the saved views by name.</summary>
public sealed class ListViewPageEntry
{
    public ListViewState? Last { get; set; }

    public Dictionary<string, ListViewState> Views { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Keeps each account's list filters in <c>list-views.json</c> in the data folder: per account ID, per page, the last filters
/// used and the saved views. Local to this computer and never synced, like <c>notifications.json</c>: not in <c>AppSettings</c>,
/// which travels with the database and syncs (CODEBASE.md §14.3). A file that can't be read gives nothing (logged); a failed
/// write is logged. Never throws for a missing or broken file.
/// </summary>
public sealed class ListViewStore
{
    public const string FileName = "list-views.json";

    /// <summary>The longest view name kept (longer names are cut).</summary>
    public const int MaxNameLength = 60;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly Func<string> _path;

    /// <param name="path">The file; read each time, so the store follows the data folder in use.</param>
    public ListViewStore(Func<string> path) => _path = path;

    /// <summary>The store in the data folder in use (<see cref="GlobalConfig.appFolder"/>).</summary>
    public static ListViewStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));

    /// <summary>The filters the account last used on the page, or null.</summary>
    public ListViewState? LoadLast(int userId, string page) => Entry(ReadAll(), userId, page)?.Last;

    /// <summary>Stores the filters the account last used on the page; false (logged) when the file can't be written.</summary>
    public bool SaveLast(int userId, string page, ListViewState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var all = ReadAll();
        EntryFor(all, userId, page).Last = new ListViewState(state);
        return Write(all);
    }

    /// <summary>The names of the account's saved views of the page, in name order.</summary>
    public IReadOnlyList<string> ViewNames(int userId, string page) =>
        Entry(ReadAll(), userId, page)?.Views.Keys.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList()
        ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>The saved view called <paramref name="name"/>, or null.</summary>
    public ListViewState? LoadView(int userId, string page, string name) =>
        Entry(ReadAll(), userId, page) is { } entry && Find(entry, name) is { } key ? entry.Views[key] : null;

    /// <summary>
    /// Saves <paramref name="state"/> as the view <paramref name="name"/> (trimmed, at most <see cref="MaxNameLength"/>
    /// characters); a view of the same name (any case) is replaced. False for an empty name or a failed write.
    /// </summary>
    public bool SaveView(int userId, string page, string name, ListViewState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (CleanName(name) is not { } clean) return false;
        var all = ReadAll();
        var entry = EntryFor(all, userId, page);
        if (Find(entry, clean) is { } existing) entry.Views.Remove(existing);
        entry.Views[clean] = new ListViewState(state);
        return Write(all);
    }

    /// <summary>Removes the saved view; false when there is none of that name or the file can't be written.</summary>
    public bool DeleteView(int userId, string page, string name)
    {
        var all = ReadAll();
        if (Entry(all, userId, page) is not { } entry || Find(entry, name) is not { } key) return false;
        entry.Views.Remove(key);
        return Write(all);
    }

    /// <summary>The name as it is stored: trimmed and cut to <see cref="MaxNameLength"/>; null when nothing is left.</summary>
    public static string? CleanName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        return trimmed.Length > MaxNameLength ? trimmed[..MaxNameLength].TrimEnd() : trimmed;
    }

    private static string? Find(ListViewPageEntry entry, string name) =>
        CleanName(name) is { } clean ? entry.Views.Keys.FirstOrDefault(k => string.Equals(k, clean, StringComparison.CurrentCultureIgnoreCase)) : null;

    private static string Key(int userId) => userId.ToString(CultureInfo.InvariantCulture);

    private static ListViewPageEntry? Entry(Dictionary<string, Dictionary<string, ListViewPageEntry>> all, int userId, string page) =>
        all.TryGetValue(Key(userId), out var pages) && pages is not null && pages.TryGetValue(page, out var entry) ? entry : null;

    private static ListViewPageEntry EntryFor(Dictionary<string, Dictionary<string, ListViewPageEntry>> all, int userId, string page)
    {
        if (!all.TryGetValue(Key(userId), out var pages) || pages is null) all[Key(userId)] = pages = new Dictionary<string, ListViewPageEntry>(StringComparer.Ordinal);
        if (!pages.TryGetValue(page, out var entry) || entry is null) pages[page] = entry = new ListViewPageEntry();
        entry.Views ??= new Dictionary<string, ListViewState>(StringComparer.Ordinal);
        return entry;
    }

    private bool Write(Dictionary<string, Dictionary<string, ListViewPageEntry>> all)
    {
        var path = _path();
        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            File.WriteAllText(path, JsonSerializer.Serialize(all, Options));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not save {FileName}", e);
            return false;
        }
    }

    private Dictionary<string, Dictionary<string, ListViewPageEntry>> ReadAll()
    {
        var path = _path();
        try
        {
            if (File.Exists(path) &&
                JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, ListViewPageEntry>>>(File.ReadAllText(path), Options) is { } read)
            {
                // Entries an older or hand-edited file left empty read as nothing.
                foreach (var pages in read.Values.Where(p => p is not null))
                    foreach (var entry in pages.Values.Where(e => e is not null))
                        entry.Views ??= new Dictionary<string, ListViewState>(StringComparer.Ordinal);
                return read;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            LogService.Warn($"Using no remembered list filters ({FileName} unreadable)", e);
        }
        return new Dictionary<string, Dictionary<string, ListViewPageEntry>>(StringComparer.Ordinal);
    }
}

/// <summary>
/// Remembers a list page's filters for the signed-in account: <see cref="Restore"/> when the shell opens the page (or pops
/// it out), <see cref="Remember"/> when it is left, its window closes, or the account signs out or exits. Pages that are not
/// <see cref="IListViewPage"/> are left alone. Off when <see cref="Store"/> is null (the test run turns it off; the tests of
/// this feature give it their own store).
/// </summary>
public static class ListViewMemory
{
    public static ListViewStore? Store { get; set; } = ListViewStore.Default;

    /// <summary>The signed-in account's ID, or null (nothing is kept when no one is signed in).</summary>
    public static int? UserId => GlobalConfig.currentUser?.UserId;

    /// <summary>Puts back the filters the signed-in account last used on <paramref name="page"/>, if any.</summary>
    public static void Restore(object? page)
    {
        if (page is not IListViewPage listPage || Store is not { } store || UserId is not { } userId) return;
        if (store.LoadLast(userId, listPage.ListViewKey) is { } state) listPage.ApplyListView(state);
    }

    /// <summary>
    /// Stores <paramref name="page"/>'s filters as the last ones of <paramref name="userId"/>: the account that opened the page
    /// (a page left after a sign-out belongs to the account that signed out), or the signed-in account when null.
    /// </summary>
    public static void Remember(object? page, int? userId = null)
    {
        if (page is not IListViewPage listPage || Store is not { } store || (userId ?? UserId) is not { } id) return;
        store.SaveLast(id, listPage.ListViewKey, listPage.CaptureListView());
    }
}
