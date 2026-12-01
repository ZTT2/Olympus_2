using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Keeps each account's layout of the testing dialog's Tests tab in <see cref="AppSettings"/> ("Testing.&lt;user id&gt;.Layout"):
/// <c>tabs</c> (the Data Entry tab and the section tabs) or <c>sideBySide</c> (Data Entry on the left, a section on the right).
/// </summary>
public static class TestingLayoutStore
{
    public const string Tabs = "tabs";
    public const string SideBySide = "sideBySide";

    private static string? Key => GlobalConfig.currentUser?.UserId is { } id ? $"Testing.{id}.Layout" : null;

    /// <summary>True when the signed-in account last chose Side by side; false when no one is signed in or it cannot be read (logged).</summary>
    public static bool LoadSideBySide()
    {
        if (Key is not { } key) return false;
        try { return AppSettings.Get(key) == SideBySide; }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the testing dialog layout.", e);
            return false;
        }
    }

    /// <summary>Keeps the signed-in account's layout (nothing when no one is signed in; a failure is logged).</summary>
    public static void Save(bool sideBySide)
    {
        if (Key is not { } key) return;
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, key, sideBySide ? SideBySide : Tabs);
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not keep the testing dialog layout.", e);
        }
    }
}
