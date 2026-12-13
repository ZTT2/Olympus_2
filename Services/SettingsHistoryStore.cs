using System;
using System.Collections.Generic;
using System.IO;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// One recorded setting change (SET.20): when, in which Settings section, what changed, from what to what, and the stored value
/// to put back (<see cref="Key"/> and <see cref="BeforeValue"/>; null when the change cannot be undone from the history).
/// </summary>
public sealed class SettingsChange
{
    public DateTime When { get; set; }
    public string Section { get; set; } = "";
    public string What { get; set; } = "";
    public string Before { get; set; } = "";
    public string After { get; set; } = "";
    public string? Key { get; set; }
    public string? BeforeValue { get; set; }
}

/// <summary>An account's recent setting changes on this computer, newest first (at most <see cref="SettingsHistoryStore.Limit"/>).</summary>
public sealed class SettingsHistoryState
{
    public List<SettingsChange> Changes { get; set; } = new();
}

/// <summary>
/// Settings › Change history (SET.20): <c>settings-history.json</c> in the data folder, per account ID, local and never synced
/// (<see cref="AccountStateStore{T}"/>).
/// </summary>
public sealed class SettingsHistoryStore(Func<string> path) : AccountStateStore<SettingsHistoryState>(path, FileName)
{
    public const string FileName = "settings-history.json";

    /// <summary>The most changes kept per account.</summary>
    public const int Limit = 50;

    public static SettingsHistoryStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));

    /// <summary>Adds a change at the top, keeping the newest <see cref="Limit"/>; false (logged) when it can't be written.</summary>
    public bool Add(int userId, SettingsChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var state = Load(userId);
        state.Changes.Insert(0, change);
        if (state.Changes.Count > Limit) state.Changes.RemoveRange(Limit, state.Changes.Count - Limit);
        return Save(userId, state);
    }
}
