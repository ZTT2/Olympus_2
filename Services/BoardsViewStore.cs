using System;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Planning;

namespace Olympus_2.Services;

/// <summary>
/// The Boards page's view choices kept per account in AppSettings (<c>Boards.&lt;user id&gt;.&lt;name&gt;</c>): show card age
/// (BRD.08), show hours and the daily capacity (BRD.05). Read and written quietly: a failure only loses the choice.
/// </summary>
public static class BoardsViewStore
{
    private static string? Key(string name) => GlobalConfig.currentUser?.UserId is { } id ? $"Boards.{id}.{name}" : null;

    public static bool LoadShowAge() => Read("ShowAge") != "0";
    public static void SaveShowAge(bool show) => Write("ShowAge", show ? "1" : "0");

    public static bool LoadShowHours() => Read("ShowHours") != "0";
    public static void SaveShowHours(bool show) => Write("ShowHours", show ? "1" : "0");

    public static double LoadCapacity() =>
        double.TryParse(Read("Capacity"), NumberStyles.Float, CultureInfo.InvariantCulture, out var hours) && hours is > 0 and <= 24
            ? hours
            : WorkLoad.DefaultCapacityHours;

    public static void SaveCapacity(double hours) => Write("Capacity", hours.ToString(CultureInfo.InvariantCulture));

    private static string? Read(string name)
    {
        if (Key(name) is not { } key) return null;
        try { return AppSettings.Get(key); }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the Boards settings.", e);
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
            LogService.Warn("Could not keep the Boards settings.", e);
        }
    }
}
