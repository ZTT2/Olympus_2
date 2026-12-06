using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Cbt;

namespace Olympus_2.Services;

/// <summary>
/// Keeps each account's CBT page choices in <see cref="AppSettings"/>: the view (<c>Cbt.&lt;user id&gt;.View</c>: Page or Shelves) and
/// the pages it opened last (<c>Cbt.&lt;user id&gt;.Recent</c>: "Library:section id" entries, newest first, the id empty for a
/// library's top page). Nothing is kept when no one is signed in; a failure is logged and the page goes on with the defaults.
/// </summary>
public static class CbtViewStore
{
    public const string Page = "page";
    public const string Shelves = "shelves";

    /// <summary>How many recently viewed pages are kept.</summary>
    public const int RecentCount = 6;

    private static string? Key(string name) => GlobalConfig.currentUser?.UserId is { } id ? $"Cbt.{id}.{name}" : null;

    public static bool LoadShelves() => Read("View") == Shelves;

    public static void SaveShelves(bool shelves) => Write("View", shelves ? Shelves : Page);

    /// <summary>The recently viewed pages, newest first.</summary>
    public static List<(string Library, int? SectionId)> LoadRecent() => ParseRecent(Read("Recent"));

    public static void SaveRecent(IEnumerable<(string Library, int? SectionId)> pages) => Write("Recent", FormatRecent(pages));

    internal static List<(string Library, int? SectionId)> ParseRecent(string? text)
    {
        var result = new List<(string, int?)>();
        foreach (var entry in (text ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = entry.Split(':');
            if (parts.Length != 2 || !CbtLibraries.IsKnown(parts[0])) continue;
            int? section = int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;
            if (section is null && parts[1].Length > 0) continue;
            if (!result.Contains((parts[0], section))) result.Add((parts[0], section));
        }
        return result.Take(RecentCount).ToList();
    }

    internal static string FormatRecent(IEnumerable<(string Library, int? SectionId)> pages) =>
        string.Join(";", pages.Distinct().Take(RecentCount)
            .Select(p => $"{p.Library}:{p.SectionId?.ToString(CultureInfo.InvariantCulture)}"));

    private static string? Read(string name)
    {
        if (Key(name) is not { } key) return null;
        try { return AppSettings.Get(key); }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the CBT page settings.", e);
            return null;
        }
    }

    private static void Write(string name, string value)
    {
        if (Key(name) is not { } key) return;
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, key, value);
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not keep the CBT page settings.", e);
        }
    }
}
