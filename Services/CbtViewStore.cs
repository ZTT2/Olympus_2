using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Cbt;

namespace Olympus_2.Services;

/// <summary>
/// Keeps each account's CBT page choices in <see cref="AppSettings"/>: the view (<c>Cbt.&lt;user id&gt;.View</c>: Page or Cards; the older value "shelves" reads as Cards), whether the
/// Cards view shows a description line under each content row (<c>.Descriptions</c>), whether its side panel is open (<c>.Panel</c>), and
/// the pages it opened last (<c>Cbt.&lt;user id&gt;.Recent</c>: "Library:section id" entries, newest first, the id empty for a
/// library's top page). Nothing is kept when no one is signed in; a failure is logged and the page goes on with the defaults.
/// </summary>
public static class CbtViewStore
{
    public const string Page = "page";
    public const string Cards = "cards";

    /// <summary>The Cards view's value before 2.49.0 (D288: the Shelves view became the Cards view).</summary>
    private const string OldShelves = "shelves";

    /// <summary>How many recently viewed pages are kept.</summary>
    public const int RecentCount = 6;

    private static string? Key(string name) => GlobalConfig.currentUser?.UserId is { } id ? $"Cbt.{id}.{name}" : null;

    public static bool LoadCards() => Read("View") is Cards or OldShelves;

    public static void SaveCards(bool cards) => Write("View", cards ? Cards : Page);

    /// <summary>The Cards view shows one description line under each content row (off by default).</summary>
    public static bool LoadDescriptions() => Read("Descriptions") == "on";

    public static void SaveDescriptions(bool on) => Write("Descriptions", on ? "on" : "off");

    /// <summary>The Cards view's side panel (preview and addenda) is open (on by default).</summary>
    public static bool LoadPanel() => Read("Panel") != "closed";

    public static void SavePanel(bool open) => Write("Panel", open ? "open" : "closed");

    /// <summary>Related items show under each content block (CBT.14; on by default).</summary>
    public static bool LoadRelated() => Read("Related") != "off";

    public static void SaveRelated(bool on) => Write("Related", on ? "on" : "off");

    /// <summary>A search result shows in the preview beside the results instead of opening its page (CBT.13; on by default).</summary>
    public static bool LoadPreview() => Read("Preview") != "off";

    public static void SavePreview(bool on) => Write("Preview", on ? "on" : "off");

    /// <summary>When the account last opened the CBT page on this computer (CBT-09: what is New since), UTC; null the first time.</summary>
    public static DateTime? LoadLastVisit() =>
        DateTime.TryParse(Read("LastVisit"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at.ToUniversalTime() : null;

    public static void SaveLastVisit(DateTime utc) => Write("LastVisit", utc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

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
