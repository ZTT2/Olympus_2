using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Keeps each account's Site Workspace choices in <see cref="AppSettings"/>: the Units tab's view
/// (<c>SiteWorkspace.&lt;user id&gt;.UnitsView</c>: list or floorplan). Nothing is kept when no one is signed in; a failure
/// is logged and the page goes on with the list.
/// </summary>
public static class SiteWorkspaceViewStore
{
    public const string List = "list";
    public const string FloorPlan = "floorplan";

    private static string? Key(string name) => GlobalConfig.currentUser?.UserId is { } id ? $"SiteWorkspace.{id}.{name}" : null;

    public static bool LoadUnitsFloorPlan() => Read("UnitsView") == FloorPlan;

    public static void SaveUnitsFloorPlan(bool floorPlan) => Write("UnitsView", floorPlan ? FloorPlan : List);

    /// <summary>Whether the Sites and units tree is folded to its rail (<c>SiteWorkspace.&lt;user id&gt;.TreeCollapsed</c>, Ctrl+B).</summary>
    public static bool LoadTreeCollapsed() => Read("Tree") == Rail;

    public static void SaveTreeCollapsed(bool collapsed) => Write("Tree", collapsed ? Rail : "tree");

    private const string Rail = "rail";

    /// <summary>Whether the lists of sites open with the site groups (<c>SiteWorkspace.&lt;user id&gt;.SiteGroupsFirst</c>; off unless turned on).</summary>
    public static bool LoadSiteGroupsFirst() => Read("SiteGroupsFirst") == "on";

    public static void SaveSiteGroupsFirst(bool on) => Write("SiteGroupsFirst", on ? "on" : "off");

    /// <summary>Whether the Units tab shows each unit's trend column (SWS.10; on unless turned off).</summary>
    public static bool LoadShowUnitTrends() => Read("UnitTrends") != "off";

    public static void SaveShowUnitTrends(bool show) => Write("UnitTrends", show ? "on" : "off");

    /// <summary>Whether the account uses lone-worker check-in (B3.02; off unless turned on in the site's menu).</summary>
    public static bool LoadLoneWorker() => Read("LoneWorker") == "on";

    public static void SaveLoneWorker(bool on) => Write("LoneWorker", on ? "on" : "off");

    private static string? Read(string name)
    {
        if (Key(name) is not { } key) return null;
        try { return AppSettings.Get(key); }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the Site Workspace settings.", e);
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
            LogService.Warn("Could not keep the Site Workspace settings.", e);
        }
    }
}
