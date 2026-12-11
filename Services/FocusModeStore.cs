using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.ViewModels;

namespace Olympus_2.Services;

/// <summary>
/// Keeps each account's Focus mode choices (glossary: Focus mode): the layout (Whole page, Table pages, Row by row, One reading)
/// and the features switched on, in <see cref="AppSettings"/> "Testing.&lt;user id&gt;.FocusModeOptions" as
/// <see cref="FocusModeOptions.ToText"/>. Whether Focus mode is on at all stays in <see cref="TestingLayoutStore"/>.
/// </summary>
public static class FocusModeStore
{
    private static string? Key => GlobalConfig.currentUser?.UserId is { } id ? $"Testing.{id}.FocusModeOptions" : null;

    /// <summary>The signed-in account's choices; the defaults (Whole page) when no one is signed in or they cannot be read (logged).</summary>
    public static FocusModeOptions Load()
    {
        if (Key is not { } key) return new FocusModeOptions();
        try { return FocusModeOptions.Parse(AppSettings.Get(key)); }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the Focus mode choices.", e);
            return new FocusModeOptions();
        }
    }

    /// <summary>Keeps the signed-in account's choices (nothing when no one is signed in; a failure is logged).</summary>
    public static void Save(FocusModeOptions options)
    {
        if (Key is not { } key) return;
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, key, options.ToText());
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not keep the Focus mode choices.", e);
        }
    }
}
