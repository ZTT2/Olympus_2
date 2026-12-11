using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Keeps each account's layout of the testing dialog's Tests tab in <see cref="AppSettings"/> ("Testing.&lt;user id&gt;.Layout"):
/// <c>tabs</c> (the Data Entry tab and the section tabs) or <c>sideBySide</c> (Data Entry on the left, a section on the right);
/// the Report preview switch ("Testing.&lt;user id&gt;.ReportPreview": <c>on</c> or <c>off</c>); and focus mode
/// ("Testing.&lt;user id&gt;.FocusMode": <c>on</c> or <c>off</c>).
/// </summary>
public static class TestingLayoutStore
{
    public const string Tabs = "tabs";
    public const string SideBySide = "sideBySide";
    private const string On = "on";
    private const string Off = "off";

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

    private static string? PreviewKey => GlobalConfig.currentUser?.UserId is { } id ? $"Testing.{id}.ReportPreview" : null;

    /// <summary>True when the signed-in account last left the Report preview switch on; false when no one is signed in or it cannot be read (logged).</summary>
    public static bool LoadReportPreview()
    {
        if (PreviewKey is not { } key) return false;
        try { return AppSettings.Get(key) == On; }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the testing dialog's report preview choice.", e);
            return false;
        }
    }

    /// <summary>Keeps the signed-in account's Report preview switch (nothing when no one is signed in; a failure is logged).</summary>
    public static void SaveReportPreview(bool shown)
    {
        if (PreviewKey is not { } key) return;
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, key, shown ? On : Off);
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not keep the testing dialog's report preview choice.", e);
        }
    }

    private static string? FocusKey => GlobalConfig.currentUser?.UserId is { } id ? $"Testing.{id}.FocusMode" : null;

    /// <summary>True when the signed-in account last left focus mode on; false when no one is signed in or it cannot be read (logged).</summary>
    public static bool LoadFocusMode()
    {
        if (FocusKey is not { } key) return false;
        try { return AppSettings.Get(key) == On; }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the testing dialog's focus mode choice.", e);
            return false;
        }
    }

    /// <summary>Keeps the signed-in account's focus mode choice (nothing when no one is signed in; a failure is logged).</summary>
    public static void SaveFocusMode(bool on)
    {
        if (FocusKey is not { } key) return;
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, key, on ? On : Off);
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not keep the testing dialog's focus mode choice.", e);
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

    /// <summary>
    /// An on/off choice of the signed-in account ("Testing.&lt;user id&gt;.&lt;name&gt;": the follow-up preview before Complete, TST.10);
    /// <paramref name="fallback"/> when no one is signed in, nothing is kept or it cannot be read (logged).
    /// </summary>
    public static bool LoadFlag(string name, bool fallback)
    {
        if (GlobalConfig.currentUser?.UserId is not { } id) return fallback;
        try
        {
            return AppSettings.Get($"Testing.{id}.{name}") switch { On => true, Off => false, _ => fallback };
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn($"Could not read the testing dialog's {name} choice.", e);
            return fallback;
        }
    }

    /// <summary>Keeps an on/off choice of the signed-in account (nothing when no one is signed in; a failure is logged).</summary>
    public static void SaveFlag(string name, bool on)
    {
        if (GlobalConfig.currentUser?.UserId is not { } id) return;
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, $"Testing.{id}.{name}", on ? On : Off);
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn($"Could not keep the testing dialog's {name} choice.", e);
        }
    }
}
