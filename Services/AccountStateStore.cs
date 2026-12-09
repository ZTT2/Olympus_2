using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Olympus_2.Services;

/// <summary>
/// Keeps one small state object per account in a JSON file in the data folder, keyed by account ID. Local to this computer and
/// never synced, like <c>display-settings.json</c>: not in <c>AppSettings</c>, which travels with the database and syncs
/// (CODEBASE.md §14.3). A file that can't be read gives the defaults (logged); a failed write is logged.
/// </summary>
/// <typeparam name="T">The account's state; a new <typeparamref name="T"/> is the defaults.</typeparam>
public abstract class AccountStateStore<T> where T : class, new()
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly Func<string> _path;
    private readonly string _fileName;

    /// <param name="path">The file; read each time, so the store follows the data folder in use.</param>
    /// <param name="fileName">The file's name, for the log.</param>
    protected AccountStateStore(Func<string> path, string fileName)
    {
        _path = path;
        _fileName = fileName;
    }

    /// <summary>The account's state, or the defaults when it has none or the file can't be read.</summary>
    public T Load(int userId) => ReadAll().TryGetValue(Key(userId), out var state) && state is not null ? state : new T();

    /// <summary>Stores the account's state, keeping every other account's; false (logged) when the file can't be written.</summary>
    public bool Save(int userId, T state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var all = ReadAll();
        all[Key(userId)] = state;
        var path = _path();
        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            File.WriteAllText(path, JsonSerializer.Serialize(all, Options));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not save {_fileName}", e);
            return false;
        }
    }

    private static string Key(int userId) => userId.ToString(CultureInfo.InvariantCulture);

    private Dictionary<string, T> ReadAll()
    {
        var path = _path();
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, T>>(File.ReadAllText(path), Options) is { } read)
                return read;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            LogService.Warn($"Using the defaults ({_fileName} unreadable)", e);
        }
        return new Dictionary<string, T>();
    }
}
