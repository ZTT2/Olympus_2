using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.FloorMaps;

namespace Olympus_2.Services;

/// <summary>
/// The Floor Maps tab's choices kept per account in AppSettings (<c>FloorMaps.&lt;user id&gt;.&lt;name&gt;</c>): the marker
/// label. Read and written quietly: a failure only loses the choice.
/// </summary>
public static class FloorMapViewStore
{
    private static string? Key(string name) => GlobalConfig.currentUser?.UserId is { } id ? $"FloorMaps.{id}.{name}" : null;

    public static MarkerLabel LoadLabel() => Enum.TryParse<MarkerLabel>(Read("Label"), out var label) ? label : MarkerLabel.Room;

    public static void SaveLabel(MarkerLabel label) => Write("Label", label.ToString());

    private static string? Read(string name)
    {
        if (Key(name) is not { } key) return null;
        try { return AppSettings.Get(key); }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the Floor Maps settings.", e);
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
            LogService.Warn("Could not keep the Floor Maps settings.", e);
        }
    }
}
